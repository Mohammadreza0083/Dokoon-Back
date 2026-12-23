using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

public sealed class RestaurantOrderVolumes(OrderingDbContext db) : IRestaurantOrderVolumes
{
    public async Task<IReadOnlyDictionary<Guid, RestaurantOrderVolume>> SinceAsync(IReadOnlyCollection<Guid> restaurantIds,
        DateTimeOffset since, CancellationToken ct)
        => await db.Orders.Where(order => restaurantIds.Contains(order.RestaurantId)
                && order.Status == OrderStatus.Delivered && order.DeliveredAt >= since)
            .GroupBy(order => order.RestaurantId)
            .Select(orders => new { RestaurantId = orders.Key, Orders = orders.Count(), Revenue = orders.Sum(order => order.Total) })
            .ToDictionaryAsync(row => row.RestaurantId, row => new RestaurantOrderVolume(row.Orders, row.Revenue), ct);
}
