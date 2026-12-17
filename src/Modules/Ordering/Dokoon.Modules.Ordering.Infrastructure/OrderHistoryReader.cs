using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class OrderHistoryReader(OrderingDbContext db)
    : ICustomerOrderHistory, ICustomerFoodHistory, IOrderNotificationInfo
{
    private static readonly OrderStatus[] PriorOrderStatuses =
    [
        OrderStatus.Placed, OrderStatus.Accepted, OrderStatus.Preparing, OrderStatus.Ready,
        OrderStatus.OnTheWay, OrderStatus.Delivered,
    ];

    public Task<bool> HasPriorOrderAsync(Guid customerUserId, CancellationToken ct)
        => db.Orders.AnyAsync(order => order.CustomerUserId == customerUserId && PriorOrderStatuses.Contains(order.Status), ct);

    public Task<DateTimeOffset?> LastDeliveredWithFoodAsync(Guid customerUserId, Guid foodId, CancellationToken ct)
        => db.Orders.Where(order => order.CustomerUserId == customerUserId && order.Status == OrderStatus.Delivered
                && order.DeliveredAt != null && order.Lines.Any(line => line.FoodId == foodId))
            .OrderByDescending(order => order.DeliveredAt)
            .Select(order => order.DeliveredAt)
            .FirstOrDefaultAsync(ct);

    public Task<OrderNotificationInfo?> GetAsync(Guid orderId, CancellationToken ct)
        => db.Orders.Where(order => order.Id == orderId)
            .Select(order => new OrderNotificationInfo(order.Id, order.Number, order.CustomerUserId, order.RestaurantId,
                order.RestaurantName, order.Fulfillment, order.PaymentStatus,
                order.PayMethod == Order.Cash || order.PaidPaymentId != null))
            .SingleOrDefaultAsync(ct);
}
