using System.Globalization;
using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record FreezeCourierStatementCommand(Guid ActorUserId, Guid DirectoryBeneficiaryId, bool? IsFleet, Guid CityId,
    DateOnly? PeriodStart, string? Reason, string? Password)
    : ICommand<Result<FrozenStatementDto>>, IAdminRequest, INonTransactionalCommand
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed class FreezeCourierStatementValidator : AbstractValidator<FreezeCourierStatementCommand>
{
    public FreezeCourierStatementValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.DirectoryBeneficiaryId).NotEmpty();
        RuleFor(command => command.IsFleet).NotNull();
        RuleFor(command => command.CityId).NotEmpty();
        RuleFor(command => command.PeriodStart).Must(value => value is { } day && day > DateOnly.MinValue && day.Year < 9999);
        RuleFor(command => command.Reason).Must(reason => reason?.Trim().Length is >= 10 and <= 500);
        RuleFor(command => command.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class FreezeCourierStatementHandler(IAdminCityScope scopes, IAdminRiskConfirmation confirmation,
    ICourierStatementBeneficiaries beneficiaries, ICourierStatementLedger ledger, TimeProvider clock,
    PayoutApprovalPolicy payoutPolicy, IPayoutAccounts accounts)
    : ICommandHandler<FreezeCourierStatementCommand, Result<FrozenStatementDto>>
{
    public async ValueTask<Result<FrozenStatementDto>> Handle(FreezeCourierStatementCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = await scopes.GetAsync(command.ActorUserId, cancellationToken);
        if (scope is null || !scope.Allows(command.CityId))
        {
            return CommonErrors.Forbidden;
        }

        var verified = await confirmation.VerifyAsync(command.ActorUserId, command.Password!, cancellationToken);
        if (verified.IsFailure)
        {
            return verified.Error;
        }

        var isFleet = command.IsFleet!.Value;
        var beneficiary = isFleet
            ? command.DirectoryBeneficiaryId
            : await beneficiaries.CourierUserIdAsync(command.DirectoryBeneficiaryId, cancellationToken);
        if (beneficiary is not { } beneficiaryId)
        {
            return CommonErrors.NotFound;
        }

        var result = await ledger.FreezeAsync(new CourierStatementFreeze(beneficiaryId, isFleet, command.CityId,
            command.PeriodStart!.Value, command.ActorUserId, clock.GetUtcNow(), command.Reason!.Trim(),
            await accounts.CurrentAsync(CourierStatementPresentation.PayoutBeneficiary(beneficiaryId, isFleet), cancellationToken)), cancellationToken);
        return result.IsFailure ? result.Error : await accounts.DescribeAsync(
            await CourierStatementPresentation.MapAsync(result.Value, beneficiaries, cancellationToken, payoutPolicy.Threshold), cancellationToken);
    }
}

internal static class CourierStatementPresentation
{
    public static CourierStatementBeneficiary Beneficiary(CourierStatementSnapshot statement)
        => new(statement.BeneficiaryId, statement.IsFleet);

    public static PayoutBeneficiary PayoutBeneficiary(Guid beneficiaryId, bool isFleet)
        => new(isFleet ? PayoutBeneficiaryKind.Fleet : PayoutBeneficiaryKind.Courier, beneficiaryId);

    public static async Task<FrozenStatementDto> MapAsync(CourierStatementSnapshot statement, ICourierStatementBeneficiaries directory,
        CancellationToken ct, long threshold = PayoutApproval.DefaultThreshold)
    {
        var names = await directory.DisplayNamesAsync([Beneficiary(statement)], ct);
        return Map(statement, names, threshold);
    }

    public static FrozenStatementDto Map(CourierStatementSnapshot statement,
        IReadOnlyDictionary<CourierStatementBeneficiary, string> names, long threshold = PayoutApproval.DefaultThreshold)
    {
        var name = names.GetValueOrDefault(Beneficiary(statement)) ?? statement.BeneficiaryId.ToString("D");
        var period = string.Create(CultureInfo.InvariantCulture, $"{statement.PeriodStart:yyyy-MM-dd} / {statement.PeriodEnd:yyyy-MM-dd}");
        var status = statement.PaidAt is not null ? "PAID" : statement.Amount < 0 ? "DEBTOR" : "PENDING";
        return new FrozenStatementDto(statement.Id, null, statement.CityId, "COURIER", name, period, status, null,
            null, null, null, null, null, null, null, null, statement.Amount, statement.PaidAt,
            statement.BeneficiaryId, statement.IsFleet, statement.Earnings, statement.CashCollected, statement.DeliveryCount,
            RequiresSecondApproval: statement.PaidAt is null && PayoutApproval.RequiresSecond(statement.Amount, threshold, statement.FirstApprovedBy),
            FirstApprovedBy: statement.FirstApprovedBy, FirstApprovedAt: statement.FirstApprovedAt)
        {
            PayoutAccountId = statement.PayoutAccountId,
        };
    }
}
