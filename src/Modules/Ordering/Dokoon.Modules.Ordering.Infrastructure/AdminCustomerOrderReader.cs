using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class AdminCustomerOrderReader(OrderingDbContext db) : IAdminCustomerOrders
{
    public async Task<IReadOnlyDictionary<Guid, AdminCustomerOrderTotals>> TotalsAsync(IReadOnlyList<Guid> ids, Guid? scopedCity,
        CancellationToken ct)
        => await Scope(db.Orders, scopedCity).Where(o => ids.Contains(o.CustomerUserId)).GroupBy(o => o.CustomerUserId)
            .Select(g => new
            {
                CustomerId = g.Key,
                Count = g.Count(o => o.Status != OrderStatus.PendingPayment && o.Status != OrderStatus.PaymentFailed),
                TotalSpent = g.Sum(o => o.Status == OrderStatus.Delivered ? o.Total : 0),
            })
            .ToDictionaryAsync(g => g.CustomerId, g => new AdminCustomerOrderTotals(g.Count, g.TotalSpent), ct);

    public async Task<IReadOnlyList<AdminCustomerOrder>> ListAsync(Guid customerId, Guid? scopedCity, Guid? afterOrderId,
        int count, CancellationToken ct)
    {
        var orders = Scope(db.Orders, scopedCity).Where(o => o.CustomerUserId == customerId);
        if (afterOrderId is { } id)
        {
            var anchor = await orders.Where(o => o.Id == id).Select(o => new { o.PlacedAt, o.Id }).SingleOrDefaultAsync(ct);
            if (anchor is null)
            {
                return [];
            }

            orders = orders.Where(o => o.PlacedAt < anchor.PlacedAt ||
                o.PlacedAt == anchor.PlacedAt && o.Id.CompareTo(anchor.Id) < 0);
        }

        var rows = await orders.OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id).Take(count)
            .Select(o => new { o.Id, o.Number, o.RestaurantName, o.Status, o.Total, o.PlacedAt }).ToListAsync(ct);
        return rows.Select(o => new AdminCustomerOrder(o.Id, o.Number, o.RestaurantName, o.Status.ToContract(), o.Total, o.PlacedAt))
            .ToArray();
    }

    private static IQueryable<Order> Scope(IQueryable<Order> orders, Guid? cityId)
        => cityId is { } city ? orders.Where(order => order.Address.CityId == city) : orders;
}
