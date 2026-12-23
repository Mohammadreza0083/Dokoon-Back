using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class OrderPaymentViewReader(OrderingDbContext db) : IOrderPaymentView
{
    public async Task<IReadOnlyList<OrderPaymentView>> GetAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
    {
        if (orderIds.Count == 0)
        {
            return [];
        }

        var rows = await db.Orders.AsNoTracking().Where(order => orderIds.Contains(order.Id))
            .Select(order => new
            {
                order.Id,
                order.Status,
                order.PaymentStatus,
                order.CustomerUserId,
                order.Total,
                order.Address.CityId,
                order.Number,
                order.PaymentDeadline
            }).ToListAsync(ct);
        return rows.Select(order => new OrderPaymentView(order.Id, order.Status.ToContract(), order.PaymentStatus,
            order.CustomerUserId, order.Total, order.PaymentDeadline, order.CityId, order.Number)).ToArray();
    }
}
