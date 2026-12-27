using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed class TicketAnsweredConsumer(NotificationConsumption notifications, INotificationFactory factory, IRestaurantCatalog catalog)
    : IIntegrationEventConsumer<TicketAnswered>
{
    private static readonly IReadOnlyDictionary<string, string> NoValues = new Dictionary<string, string>();

    public Task HandleAsync(TicketAnswered message, CancellationToken ct)
        => notifications.OnceAsync(message.EventId, nameof(TicketAnsweredConsumer), async () =>
        {
            var recipient = message.OwnerId;
            var audience = message.Role switch
            {
                "CUSTOMER" => NotificationAudience.Customer,
                "COURIER" => NotificationAudience.Courier,
                "RESTAURANT" => NotificationAudience.Restaurant,
                _ => null,
            };
            if (audience is null) return;
            if (audience == NotificationAudience.Restaurant)
            {
                if (await catalog.RestaurantOfManagerAsync(message.OwnerId, ct) is not { } restaurantId) return;
                recipient = restaurantId;
            }
            await factory.CreateAsync(NotificationKinds.TicketAnswered, audience, recipient, NoValues, "ticket", message.TicketId, message.EventId, ct);
        }, ct);
}
