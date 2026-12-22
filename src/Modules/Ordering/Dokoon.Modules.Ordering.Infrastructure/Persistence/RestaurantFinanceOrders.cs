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
            order.Fulfillment == Order.Delivery && order.CourierMode == Order.CourierDokoon,
            includeLines ? order.Lines.Select(line => new FinanceOrderLine(line.Title, line.Qty)).ToList() : new List<FinanceOrderLine>(), order.Id, order.Address.CityId, order.RestaurantName))
            .AsAsyncEnumerable();
    }
}
