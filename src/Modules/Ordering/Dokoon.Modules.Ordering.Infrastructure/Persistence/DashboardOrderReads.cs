using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

public sealed class DashboardOrderReads(OrderingDbContext db) : IDashboardOrderReads
{
    public IAsyncEnumerable<DashboardOrder> StreamAsync(Guid? cityId, DateTimeOffset from, DateTimeOffset until)
        => db.Orders.Where(order => order.PlacedAt >= from && order.PlacedAt < until
                && (cityId == null || order.Address.CityId == cityId) && order.Status != OrderStatus.PendingPayment && order.Status != OrderStatus.PaymentFailed)
            .Select(order => new DashboardOrder(order.RestaurantId, order.RestaurantName, order.PlacedAt,
                order.Status == OrderStatus.Delivered && (order.PayMethod != Order.Cash || order.PaymentStatus == Order.CashCollected)
                    ? order.Total : (long?)null))
            .AsAsyncEnumerable();
}
