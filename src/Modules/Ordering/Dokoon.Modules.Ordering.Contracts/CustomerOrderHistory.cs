namespace Dokoon.Modules.Ordering.Contracts;

public interface ICustomerOrderHistory
{
    Task<bool> HasPriorOrderAsync(Guid customerUserId, CancellationToken ct);
}

public interface ICustomerFoodHistory
{
    Task<DateTimeOffset?> LastDeliveredWithFoodAsync(Guid customerUserId, Guid foodId, CancellationToken ct);
}

public sealed record OrderNotificationInfo(Guid OrderId, string Number, Guid CustomerUserId, Guid RestaurantId,
    string RestaurantName, string Fulfillment, string PaymentStatus, bool WasPlaced);

public interface IOrderNotificationInfo
{
    Task<OrderNotificationInfo?> GetAsync(Guid orderId, CancellationToken ct);
}
