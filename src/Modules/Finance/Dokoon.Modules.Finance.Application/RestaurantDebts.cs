using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record RestaurantDebtDto(Guid RestaurantId, Guid CityId, string Name, long Outstanding,
    long? Cap, string Level, bool CashDisabled, DateTimeOffset? LastOffsetAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? RestaurantOutstanding = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? CheckoutCashDisabled = null);

public sealed record RestaurantDebtPage(int Page, int PageSize, int Total, IReadOnlyList<RestaurantDebtDto> Items);

public sealed record ListRestaurantDebtsQuery(Guid ActorUserId, Guid? CityId, string? Level, string? Search, int Page, int PageSize)
    : IQuery<Result<RestaurantDebtPage>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed class ListRestaurantDebtsValidator : AbstractValidator<ListRestaurantDebtsQuery>
{
    public ListRestaurantDebtsValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.CityId).NotEqual(Guid.Empty);
        RuleFor(query => query.Level).Must(level => level is null or "any" or "warn" or "capped");
        RuleFor(query => query.Search).MaximumLength(80);
        RuleFor(query => query.Page).InclusiveBetween(1, int.MaxValue / 100);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class ListRestaurantDebtsHandler(IAdminCityScope scopes, RestaurantDebtReader debts, IGlobalFinancePolicy policy,
    IRestaurantFinanceScope restaurants)
    : IQueryHandler<ListRestaurantDebtsQuery, Result<RestaurantDebtPage>>
{
    public async ValueTask<Result<RestaurantDebtPage>> Handle(ListRestaurantDebtsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null || query.CityId is { } requested && !scope.Allows(requested))
        {
            return CommonErrors.Forbidden;
        }

        var settings = await policy.ReadAsync(cancellationToken);
        // Global admins may see the actual restaurant-wide checkout threshold, even when
        // they filter to one city; a city admin must not learn a balance in another city.
        var accounts = await debts.ReadAsync(null, scope.CityId, cancellationToken);
        var restaurantTotals = scope.CityId is null
            ? accounts.GroupBy(row => row.RestaurantId).ToDictionary(group => group.Key, group => group.Sum(row => row.Outstanding))
            : null;
        var visible = accounts.Where(row => query.CityId is null || row.CityId == query.CityId).ToArray();
        var overrides = await restaurants.DebtCapOverridesAsync(visible.Select(row => row.RestaurantId).Distinct().ToArray(), cancellationToken);
        var rows = visible.Select(row =>
        {
            long? cap = overrides.TryGetValue(row.RestaurantId, out var own) ? own : settings.DefaultDebtCap;
            var total = restaurantTotals?.GetValueOrDefault(row.RestaurantId);
            return new RestaurantDebtDto(row.RestaurantId, row.CityId, row.Name, row.Outstanding, cap,
                CashDebtLimit.LevelOf(row.Outstanding, cap, settings.DebtWarnPercent), CashDebtLimit.BlocksCash(row.Outstanding, cap),
                row.LastOffsetAt, total, total is { } outstanding ? CashDebtLimit.BlocksCash(outstanding, cap) : null);
        });
        if (query.Level is CashDebtLimit.Warn or CashDebtLimit.Capped)
        {
            rows = rows.Where(row => row.Level == query.Level);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            rows = rows.Where(row => row.Name.Contains(query.Search.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        var filtered = rows.OrderByDescending(row => row.Outstanding).ThenBy(row => row.RestaurantId).ThenBy(row => row.CityId).ToArray();
        return new RestaurantDebtPage(query.Page, query.PageSize, filtered.Length,
            filtered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToArray());
    }
}

/// <summary>Combines the latest closed carry with eligible unfinalized orders, by restaurant and city.</summary>
public sealed class RestaurantDebtReader(IFrozenStatementStore statements, IRestaurantFinanceOrders orders, TimeProvider clock)
{
    public async Task<IReadOnlyList<DebtAccount>> ReadAsync(Guid? restaurantId, Guid? cityId, CancellationToken ct, bool includeNonDebt = false)
    {
        var now = clock.GetUtcNow();
        var snapshot = await statements.ReadDebtSnapshotAsync(restaurantId, cityId, ct);
        var accounts = snapshot.Accounts.ToDictionary(account => (account.RestaurantId, account.CityId));
        var accruals = await orders.AggregateDebtAccrualsAsync(restaurantId, cityId, now, snapshot.FinalizedOrders, ct);
        foreach (var order in accruals.OrderBy(order => order.LastDeliveredAt).ThenBy(order => order.RestaurantName, StringComparer.Ordinal))
        {
            var key = (order.RestaurantId, order.CityId);
            var account = accounts.GetValueOrDefault(key) ??
                new DebtAccount(order.RestaurantId, order.CityId, order.RestaurantName, 0, order.LastDeliveredAt, null);
            var amounts = RestaurantAmounts.Calculate(order.ItemsTotal, order.DeliveryFee, order.CustomerPays,
                order.CommissionRate, order.IsCash, order.CashHeldByRestaurant, order.LoghmechiCourier, order.CourierCommissionRate, order.CourierRescueDiff);
            accounts[key] = account with
            {
                Outstanding = account.Outstanding - amounts.Net * order.Count,
                Name = account.LastActivityAt <= order.LastDeliveredAt ? order.RestaurantName : account.Name,
                LastActivityAt = account.LastActivityAt <= order.LastDeliveredAt ? order.LastDeliveredAt : account.LastActivityAt,
            };
        }

        foreach (var payment in snapshot.PendingPayments ?? [])
        {
            var key = (payment.RestaurantId, payment.CityId);
            var account = accounts.GetValueOrDefault(key) ??
                new DebtAccount(payment.RestaurantId, payment.CityId, string.Empty, 0, payment.PaidAt, null);
            accounts[key] = account with { Outstanding = account.Outstanding - payment.Amount };
        }

        // Positive payable balances cannot cancel debt in a different city.
        return accounts.Values.Where(account => includeNonDebt || account.Outstanding > 0).ToArray();
    }
}
