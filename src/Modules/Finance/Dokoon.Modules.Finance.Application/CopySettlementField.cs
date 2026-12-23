using System.Globalization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record SettlementCopyDto(string Value);

internal static class SettlementBankCopy
{
    public const string BlockedReason = "NO_VERIFIED_BANK_SNAPSHOT";

    public static readonly Error Unavailable = new("PAYOUT_ACCOUNT_UNAVAILABLE",
        "Bank details cannot be copied because the frozen statement has no verified bank snapshot.", ErrorKind.Conflict)
    {
        Details = new Dictionary<string, object?> { ["reason"] = BlockedReason },
    };
}

public sealed record CopySettlementFieldCommand(Guid ActorUserId, Guid Id, string? Field)
    : ICommand<Result<SettlementCopyDto>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed class CopySettlementFieldValidator : AbstractValidator<CopySettlementFieldCommand>
{
    public CopySettlementFieldValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Field).Must(field => field is "AMOUNT" or "SHEBA" or "HOLDER");
    }
}

public sealed class CopySettlementFieldHandler(IAdminCityScope scopes, IFrozenStatementStore store, IAdminAuditLog audit, ICourierStatementLedger? courierStatements = null)
    : ICommandHandler<CopySettlementFieldCommand, Result<SettlementCopyDto>>
{
    public async ValueTask<Result<SettlementCopyDto>> Handle(CopySettlementFieldCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = await scopes.GetAsync(command.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var statement = await store.FindAsync(command.Id, scope.CityId, cancellationToken);
        var courier = statement is null && courierStatements is not null
            ? await courierStatements.FindAsync(command.Id, scope.CityId, cancellationToken)
            : null;
        var net = statement?.Net ?? courier?.Amount;
        if (net is not { } amount)
        {
            return CommonErrors.NotFound;
        }

        if (command.Field != "AMOUNT")
        {
            return SettlementBankCopy.Unavailable;
        }

        if (amount <= 0)
        {
            return new Error("NOT_PAYABLE", "The frozen statement has no payable amount.", ErrorKind.Conflict);
        }

        var action = courier switch
        {
            { IsFleet: true } => "fleet.settlement.amount.copied",
            not null => "courier.settlement.amount.copied",
            _ => "restaurant.settlement.amount.copied",
        };
        await audit.WriteAsync(command.ActorUserId, action, command.Id.ToString(), cancellationToken);
        return new SettlementCopyDto(amount.ToString(CultureInfo.InvariantCulture));
    }
}
