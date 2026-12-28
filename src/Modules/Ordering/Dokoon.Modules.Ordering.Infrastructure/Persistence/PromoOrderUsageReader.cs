using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

public sealed class PromoOrderUsageReader(OrderingDbContext db, IUserDirectory users) : IPromoOrderUsage
{
    public async Task<PromoOrderUsagePage> ListAsync(Guid promoId, Guid? cityId, int skip, int take, CancellationToken ct)
    {
        // Checkout writes the promo ID after the reservation succeeds. Reading committed orders
        // avoids orphan reservations and applies failures immediately, without waiting for outbox release.
        var orders = db.Orders.AsNoTracking().Where(order => order.PromoId == promoId && order.Discount > 0
            && order.Status != OrderStatus.CanceledByAdmin && order.Status != OrderStatus.CanceledByCustomer
            && order.Status != OrderStatus.Rejected && order.Status != OrderStatus.Expired
            && order.Status != OrderStatus.PaymentFailed);
        if (cityId is { } city)
        {
            orders = orders.Where(order => order.Address.CityId == city);
        }

        var total = await orders.CountAsync(ct);
        var page = await orders.OrderByDescending(order => order.PlacedAt).ThenByDescending(order => order.Id)
            .Skip(skip).Take(take)
            .Select(order => new { order.Id, order.Number, order.CustomerUserId, order.Discount, order.PlacedAt })
            .ToArrayAsync(ct);
        var items = new List<PromoOrderUsageRow>(page.Length);
        var phones = new Dictionary<Guid, string>();
        foreach (var order in page)
        {
            if (!phones.TryGetValue(order.CustomerUserId, out var phone))
            {
                phone = RestaurantOrderText.MaskPhone(await users.PhoneOfAsync(order.CustomerUserId, ct));
                phones.Add(order.CustomerUserId, phone);
            }

            items.Add(new PromoOrderUsageRow(order.Id, order.Number, phone, order.Discount, order.PlacedAt));
        }

        return new PromoOrderUsagePage(items, total);
    }
}
