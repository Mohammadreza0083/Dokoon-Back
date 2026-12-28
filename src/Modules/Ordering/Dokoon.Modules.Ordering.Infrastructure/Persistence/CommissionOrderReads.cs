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
                // Whole basis points keep this in bigint. Multiplying by the numeric(5,2) percent directly makes EF cast
                // the amount to numeric(5,2) as well, which overflows from 1,000 toman. Integer division floors.
                group.Sum(order => (order.ItemsTotal + order.DeliveryFee) * (long)(order.CommissionPercent * 100m) / 10_000L),
                group.Sum(order => order.Fulfillment == Order.Delivery && order.CourierMode == Order.CourierDokoon
                    ? order.DeliveryFee : 0L)))
            .ToArrayAsync(ct);
    }
}
