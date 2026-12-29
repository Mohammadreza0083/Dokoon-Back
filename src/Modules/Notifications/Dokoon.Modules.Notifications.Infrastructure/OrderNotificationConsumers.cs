using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed class OrderNotificationConsumers(NotificationConsumption notifications) :
    IIntegrationEventConsumer<OrderPlaced>,
    IIntegrationEventConsumer<OrderCourierRequested>,
    IIntegrationEventConsumer<OrderStatusChanged>,
    IIntegrationEventConsumer<OrderCanceled>,
    IIntegrationEventConsumer<OrderExpired>
{
    public Task HandleAsync(OrderCourierRequested message, CancellationToken ct)
        => notifications.ForOrderAsync(message.EventId, message.OrderId, nameof(OrderNotificationConsumers),
            order => notifications.CreateForOrderAsync(order, message.EventId, NotificationKinds.OrderCourierChanged,
                NotificationAudience.Customer, ct), ct);

    public Task HandleAsync(OrderPlaced message, CancellationToken ct)
        => notifications.ForOrderAsync(message.EventId, message.OrderId, nameof(OrderNotificationConsumers),
            order => notifications.CreateForOrderAsync(order, message.EventId, NotificationKinds.RestaurantNewOrder,
                NotificationAudience.Restaurant, ct), ct);

    public Task HandleAsync(OrderStatusChanged message, CancellationToken ct)
    {
        var kind = message.Status switch
        {
            "ACCEPTED" => NotificationKinds.OrderAccepted,
            "PREPARING" when message.AcceptanceStarted => NotificationKinds.OrderAccepted,
            "READY" => NotificationKinds.OrderReadyPickup,
            "ON_THE_WAY" => NotificationKinds.OrderOnTheWay,
            "DELIVERED" => NotificationKinds.OrderDelivered,
            "REJECTED" => NotificationKinds.OrderRejected,
            _ => null,
        };
        if (kind is null)
        {
            return Task.CompletedTask;
        }

        return notifications.ForOrderAsync(message.EventId, message.OrderId, nameof(OrderNotificationConsumers), order =>
            kind == NotificationKinds.OrderReadyPickup && order.Fulfillment != "pickup"
                ? Task.CompletedTask
                : notifications.CreateForOrderAsync(order, message.EventId, kind, NotificationAudience.Customer, ct,
                    target: kind == NotificationKinds.OrderDelivered ? "rate" : "order"), ct);
    }

    public Task HandleAsync(OrderCanceled message, CancellationToken ct) => message.By switch
    {
        "customer" => notifications.ForOrderAsync(message.EventId, message.OrderId, nameof(OrderNotificationConsumers),
            order => notifications.CreateForOrderAsync(order, message.EventId, NotificationKinds.RestaurantOrderCanceled,
                NotificationAudience.Restaurant, ct), ct),
        "restaurant" => notifications.ForOrderAsync(message.EventId, message.OrderId, nameof(OrderNotificationConsumers),
            order => notifications.CreateForOrderAsync(order, message.EventId, NotificationKinds.OrderCanceledByRestaurant,
                NotificationAudience.Customer, ct), ct),
        _ => Task.CompletedTask,
    };

    public Task HandleAsync(OrderExpired message, CancellationToken ct)
        => notifications.ForOrderAsync(message.EventId, message.OrderId, nameof(OrderNotificationConsumers), async order =>
        {
            if (!order.WasPlaced)
            {
                return;
            }

            await notifications.CreateForOrderAsync(order, message.EventId, NotificationKinds.RestaurantOrderExpired,
                NotificationAudience.Restaurant, ct);
            if (order.PaymentStatus is not ("pending" or "failed"))
            {
                await notifications.CreateForOrderAsync(order, message.EventId, NotificationKinds.OrderExpired,
                    NotificationAudience.Customer, ct);
            }
        }, ct);
}
