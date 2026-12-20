using System.Text.Json;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Notifications.Application.Inbox;
using Dokoon.Modules.Notifications.Domain;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed class RestaurantRealtimeNotifier(IRealtimeBus bus)
{
    public ValueTask PublishAsync(Notification notification, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(notification);
        var data = new RestaurantNotificationDto(notification.Id, notification.Title, notification.Body,
            notification.CreatedAt, notification.ReadAt is null);
        return bus.PublishAsync(RealtimeChannels.Restaurant(notification.RecipientId),
            new RealtimeEvent("notification.created", JsonSerializer.SerializeToElement(data, JsonSerializerOptions.Web)), ct);
    }
}
