using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Payments.Contracts;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed class PaymentNotificationConsumers(NotificationConsumption notifications) : IIntegrationEventConsumer<PaymentRefunded>
{
    public Task HandleAsync(PaymentRefunded message, CancellationToken ct)
        => notifications.ForOrderAsync(message.EventId, message.OrderId, nameof(PaymentNotificationConsumers),
            order => notifications.CreateForOrderAsync(order, message.EventId, NotificationKinds.PaymentRefunded,
                NotificationAudience.Customer, ct, amount: message.AmountToman), ct);
}
