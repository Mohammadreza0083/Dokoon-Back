using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

public sealed class CommissionOrderReads(OrderingDbContext db) : ICommissionOrderReads
{
    public async Task<IReadOnlyList<OrderCommission>> SummarizeAsync(Guid? cityId, Guid? restaurantId,
        DateTimeOffset from, DateTimeOffset until, CancellationToken ct)
    {
        var orders = db.Orders.Where(order => order.Status == OrderStatus.Delivered
            && order.DeliveredAt >= from && order.DeliveredAt < until
            && (order.PayMethod != Order.Cash || order.PaymentStatus == Order.CashCollected)
            && (cityId == null || order.Address.CityId == cityId)
            && (restaurantId == null || order.RestaurantId == restaurantId));

        return await orders.GroupBy(order => new { order.Fulfillment, order.CourierMode })
            .Select(group => new OrderCommission(group.Key.Fulfillment, group.Key.CourierMode, group.Count(),
                group.Sum(order => order.ItemsTotal + order.DeliveryFee),
                // Basis points keep the multiplication in bigint; integer division floors.
                group.Sum(order => (order.ItemsTotal + (order.CourierCommissionRate == null ? order.DeliveryFee : 0L))
                    * (long)(order.CommissionPercent * 100m) / 10_000L),
                group.Sum(order => order.Fulfillment == Order.Delivery && order.CourierMode == Order.CourierLoghmechi
                    ? order.DeliveryFee : 0L),
                group.Sum(order => order.CourierMode == Order.CourierLoghmechi || order.CourierCommissionRate == null
                    ? 0L : order.DeliveryFee * (long)(order.CourierCommissionRate.Value * 100m) / 10_000L)))
            .ToArrayAsync(ct);
    }
}
