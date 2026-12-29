namespace Dokoon.Modules.Ordering.Contracts;

public sealed record FinanceOrderLine(string Name, int Quantity);

public sealed record FinanceOrder(DateTimeOffset DeliveredAt, DateTimeOffset? AcceptedAt, DateTimeOffset? ReadyAt,
    long ItemsTotal, long DeliveryFee, long CustomerPays, decimal CommissionRate, bool IsCash, long CashHeldByRestaurant,
    bool LoghmechiCourier, IReadOnlyList<FinanceOrderLine> Lines, Guid OrderId = default, Guid CityId = default, string RestaurantName = "", decimal? CourierCommissionRate = null, long CourierRescueDiff = 0);

/// <summary>Orders with identical financial inputs aggregated without changing per-order rounding.</summary>
public sealed record FinanceDebtAccrual(Guid RestaurantId, Guid CityId, string RestaurantName, DateTimeOffset LastDeliveredAt,
    long ItemsTotal, long DeliveryFee, long CustomerPays, decimal CommissionRate, bool IsCash, long CashHeldByRestaurant,
    bool LoghmechiCourier, long Count, decimal? CourierCommissionRate = null, long CourierRescueDiff = 0);

/// <summary>Delivered orders within an owned restaurant and UTC range, without customer data.</summary>
public interface IRestaurantFinanceOrders
{
    IAsyncEnumerable<FinanceOrder> StreamAsync(Guid restaurantId, DateTimeOffset? from, DateTimeOffset until,
        bool includeLines, CancellationToken ct);

    Task<IReadOnlyList<FinanceDebtAccrual>> AggregateDebtAccrualsAsync(Guid? restaurantId, Guid? cityId,
        DateTimeOffset until, IReadOnlySet<Guid> finalizedOrders, CancellationToken ct);
}
