using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class OrderPaymentViewReader(OrderingDbContext db) : IOrderPaymentView, IAdminCashPayments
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
                CityId = order.Address == null ? (Guid?)null : order.Address.CityId,
                order.Number,
                order.PaymentDeadline,
                order.PaidPaymentId,
                GrossTotal = order.ItemsTotal + order.DeliveryFee,
                order.CommissionPercent,
                CommissionBase = order.CourierCommissionRate == null ? (long?)null : order.ItemsTotal,
            }).ToListAsync(ct);
        return rows.Select(order => new OrderPaymentView(order.Id, order.Status.ToContract(), order.PaymentStatus,
            order.CustomerUserId, order.Total, order.PaymentDeadline, order.CityId, order.Number, order.PaidPaymentId,
            order.GrossTotal, order.CommissionPercent, order.CommissionBase)).ToArray();
    }

    public async Task<IReadOnlyList<CashPaymentOrder>> ListAsync(Guid? cityId, string? orderNumber, CashPaymentCursor? before,
        int take, CancellationToken ct)
    {
        var orders = CashOrders(cityId);
        if (orderNumber is { Length: > 0 })
        {
            orders = orders.Where(order => order.Number.Contains(orderNumber));
        }
        if (before is { } cursor)
        {
            orders = orders.Where(order => order.PlacedAt < cursor.PlacedAt ||
                (order.PlacedAt == cursor.PlacedAt && order.Id.CompareTo(cursor.Id) < 0));
        }

        return await CashProjection(orders.OrderByDescending(order => order.PlacedAt).ThenByDescending(order => order.Id)
            .Take(take)).ToArrayAsync(ct);
    }

    public Task<CashPaymentOrder?> FindAsync(Guid id, Guid? cityId, CancellationToken ct)
        => CashProjection(CashOrders(cityId).Where(order => order.Id == id)).SingleOrDefaultAsync(ct);

    private IQueryable<Order> CashOrders(Guid? cityId)
    {
        var orders = db.Orders.AsNoTracking().Where(order => order.PayMethod == Order.Cash);
        return cityId is { } city ? orders.Where(order => order.Address != null && order.Address.CityId == city) : orders;
    }

    private static IQueryable<CashPaymentOrder> CashProjection(IQueryable<Order> orders)
        => orders.Select(order => new CashPaymentOrder(order.Id, order.Number, order.PaymentStatus, order.Total, order.PlacedAt));
}
