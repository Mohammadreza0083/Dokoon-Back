using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Finance.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

/// <summary>How much of the debt one closed settlement took back.</summary>
public sealed record DebtOffsetDto(Guid SettlementId, long Amount, DateTimeOffset At);

/// <summary>Restaurant contract: DebtBalance (D-219). The same amount and cap that checkout uses for cash.</summary>
public sealed record DebtBalanceDto(long Outstanding, long? Cap, long? WarnAt, string Level, bool CashDisabled,
    string? CashDisabledReason, IReadOnlyList<DebtOffsetDto> LastOffsets);

public sealed record GetRestaurantDebtQuery(Guid ManagerId) : IQuery<Result<DebtBalanceDto>>;

public sealed class GetRestaurantDebtQueryValidator : AbstractValidator<GetRestaurantDebtQuery>
{
    public GetRestaurantDebtQueryValidator() => RuleFor(query => query.ManagerId).NotEmpty();
}

public sealed class GetRestaurantDebtHandler(IRestaurantCatalog catalog, IRestaurantFinanceScope restaurants,
    RestaurantDebtReader debts, IFrozenStatementStore statements, IGlobalFinancePolicy policy)
    : IQueryHandler<GetRestaurantDebtQuery, Result<DebtBalanceDto>>
{
    private const int MaxOffsets = 10;

    public async ValueTask<Result<DebtBalanceDto>> Handle(GetRestaurantDebtQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await catalog.RestaurantOfManagerAsync(query.ManagerId, cancellationToken) is not { } restaurantId)
        {
            return CommonErrors.Forbidden;
        }

        return await ReadAsync(restaurantId, cancellationToken);
    }

    public async Task<DebtBalanceDto> ReadAsync(Guid restaurantId, CancellationToken cancellationToken)
    {
        var settings = await policy.ReadAsync(cancellationToken);
        var overrides = await restaurants.DebtCapOverridesAsync([restaurantId], cancellationToken);
        var cap = overrides.TryGetValue(restaurantId, out var own) ? own : settings.DefaultDebtCap;
        var outstanding = (await debts.ReadAsync(restaurantId, null, cancellationToken)).Sum(account => account.Outstanding);
        var disabled = CashDebtLimit.BlocksCash(outstanding, cap);
        var offsets = (await statements.ListForRestaurantAsync(restaurantId, 25, cancellationToken))
            .Select(row => new DebtOffsetDto(row.Id, row.DebtCarriedIn - Math.Max(0, row.DebtPayments - row.Net), row.FrozenAt))
            .Where(offset => offset.Amount > 0).Take(MaxOffsets).ToArray();
        return new DebtBalanceDto(outstanding, cap, CashDebtLimit.WarnAt(cap, settings.DebtWarnPercent),
            CashDebtLimit.LevelOf(outstanding, cap, settings.DebtWarnPercent), disabled, disabled ? "DEBT_CAP" : null, offsets);
    }
}
