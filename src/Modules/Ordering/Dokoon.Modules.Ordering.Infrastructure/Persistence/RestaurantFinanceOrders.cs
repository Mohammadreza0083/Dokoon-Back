using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

public sealed class RestaurantFinanceOrders(OrderingDbContext db) : IRestaurantFinanceOrders
{
    public IAsyncEnumerable<FinanceOrder> StreamAsync(Guid restaurantId, DateTimeOffset? from, DateTimeOffset until,
        bool includeLines, CancellationToken ct)
    {
        var orders = db.Orders.AsNoTracking().Where(order => order.RestaurantId == restaurantId &&
            order.Status == OrderStatus.Delivered && order.DeliveredAt < until
            && (includeLines || order.PayMethod != Order.Cash || order.PaymentStatus == Order.CashCollected));
        if (from is { } start)
        {
            orders = orders.Where(order => order.DeliveredAt >= start);
        }

        return orders.Select(order => new FinanceOrder(order.DeliveredAt!.Value, order.AcceptedAt, order.ReadyAt,
            order.ItemsTotal, order.DeliveryFee, order.Total, order.CommissionPercent, order.PayMethod == Order.Cash,
            order.PaymentStatus == Order.CashCollected && (order.Fulfillment == Order.Pickup || order.CourierMode == Order.CourierOwn)
                ? order.RestaurantCashCollected ?? order.Total : 0,
            order.Fulfillment == Order.Delivery && order.CourierMode == Order.CourierLoghmechi,
            includeLines ? order.Lines.Select(line => new FinanceOrderLine(line.Title, line.Qty)).ToList() : new List<FinanceOrderLine>(), order.Id, order.Address.CityId, order.RestaurantName, order.CourierCommissionRate, order.CourierRescueDiff))
            .AsAsyncEnumerable();
    }

    public async Task<IReadOnlyList<FinanceDebtAccrual>> AggregateDebtAccrualsAsync(Guid? restaurantId, Guid? cityId,
        DateTimeOffset until, IReadOnlySet<Guid> finalizedOrders, CancellationToken ct)
    {
        var posted = finalizedOrders.ToArray();
        var orders = db.Orders.AsNoTracking().Where(order =>
            order.Status == OrderStatus.Delivered && order.DeliveredAt < until
            && (order.PayMethod != Order.Cash || order.PaymentStatus == Order.CashCollected)
            && (restaurantId == null || order.RestaurantId == restaurantId)
            && (cityId == null || order.Address.CityId == cityId)
            && !posted.Contains(order.Id));

        // Keep the exact per-order inputs so Finance owns commission and rounding rules.
        return await orders.GroupBy(order => new
        {
            order.RestaurantId,
            order.Address.CityId,
            order.RestaurantName,
            order.ItemsTotal,
            order.DeliveryFee,
            order.Total,
            order.CommissionPercent,
            order.CourierCommissionRate,
            order.CourierRescueDiff,
            IsCash = order.PayMethod == Order.Cash,
            CashHeld = order.PaymentStatus == Order.CashCollected && (order.Fulfillment == Order.Pickup || order.CourierMode == Order.CourierOwn)
                ? order.RestaurantCashCollected ?? order.Total : 0,
            LoghmechiCourier = order.Fulfillment == Order.Delivery && order.CourierMode == Order.CourierLoghmechi,
        }).Select(group => new FinanceDebtAccrual(group.Key.RestaurantId, group.Key.CityId, group.Key.RestaurantName,
            group.Max(order => order.DeliveredAt!.Value), group.Key.ItemsTotal, group.Key.DeliveryFee, group.Key.Total,
            group.Key.CommissionPercent, group.Key.IsCash, group.Key.CashHeld, group.Key.LoghmechiCourier, group.LongCount(), group.Key.CourierCommissionRate, group.Key.CourierRescueDiff))
            .ToArrayAsync(ct);
    }
}
