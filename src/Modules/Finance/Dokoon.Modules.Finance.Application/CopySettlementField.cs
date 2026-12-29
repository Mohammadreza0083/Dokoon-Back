using System.Globalization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record SettlementCopyDto(string Value)
{
    public override string ToString() => nameof(SettlementCopyDto);
}

internal static class SettlementBankCopy
{
    public const string BlockedReason = "NO_VERIFIED_BANK_SNAPSHOT";

    public static readonly Error Unavailable = new("PAYOUT_ACCOUNT_UNAVAILABLE",
        "Bank details cannot be copied because the frozen statement has no verified bank snapshot.", ErrorKind.Conflict)
    {
        Details = new Dictionary<string, object?> { ["reason"] = BlockedReason },
    };

    public static async Task<FrozenStatementDto> DescribeAsync(this IPayoutAccounts accounts, FrozenStatementDto statement, CancellationToken ct)
        => (await accounts.DescribeAsync([statement], ct))[0];

    /// <summary>Adds the masked bank details of each statement's verified account, with one read for the whole page.</summary>
    public static async Task<IReadOnlyList<FrozenStatementDto>> DescribeAsync(this IPayoutAccounts accounts,
        IReadOnlyList<FrozenStatementDto> statements, CancellationToken ct)
    {
        var ids = statements.Where(row => row.PayoutAccountId is not null).Select(row => row.PayoutAccountId!.Value).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return statements;
        }

        var summaries = await accounts.SummariesAsync(ids, ct);
        return statements.Select(row => row.PayoutAccountId is { } id && summaries.TryGetValue(id, out var account)
            ? row with { HolderName = account.HolderName, Bank = account.Bank, ShebaMasked = account.ShebaMasked, BankCopyBlockedReason = null }
            : row).ToArray();
    }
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

public sealed class CopySettlementFieldHandler(IAdminCityScope scopes, IFrozenStatementStore store, IAdminAuditLog audit, IPayoutAccounts accounts,
    ICourierStatementLedger? courierStatements = null)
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

        if (amount <= 0)
        {
            return new Error("NOT_PAYABLE", "The frozen statement has no payable amount.", ErrorKind.Conflict);
        }

        var value = amount.ToString(CultureInfo.InvariantCulture);
        if (command.Field != "AMOUNT")
        {
            // Only the account fixed on this statement: an unchecked or newer account is never offered here.
            if ((statement?.PayoutAccountId ?? courier?.PayoutAccountId) is not { } accountId
                || await accounts.FindAsync(accountId, cancellationToken) is not { } account)
            {
                return SettlementBankCopy.Unavailable;
            }

            value = command.Field == "SHEBA" ? account.Sheba : account.HolderName;
        }

        var owner = courier switch
        {
            { IsFleet: true } => "fleet",
            not null => "courier",
            _ => "restaurant",
        };
        var field = command.Field switch
        {
            "SHEBA" => "sheba",
            "HOLDER" => "holder",
            _ => "amount",
        };
        await audit.WriteAsync(command.ActorUserId, $"{owner}.settlement.{field}.copied", command.Id.ToString(), cancellationToken);
        return new SettlementCopyDto(value);
    }
}
