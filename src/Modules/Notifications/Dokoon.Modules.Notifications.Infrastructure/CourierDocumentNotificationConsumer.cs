using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Onboarding.Contracts;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed class CourierDocumentNotificationConsumer(NotificationConsumption notifications, INotificationFactory factory)
    : IIntegrationEventConsumer<CourierDocumentExpiring>
{
    private static readonly IReadOnlyDictionary<string, string> NoTemplateValues = new Dictionary<string, string>();

    public Task HandleAsync(CourierDocumentExpiring message, CancellationToken ct)
        => notifications.OnceAsync(message.EventId, nameof(CourierDocumentNotificationConsumer),
            () => factory.CreateAsync(NotificationKinds.CourierDocumentExpiring, NotificationAudience.Courier,
                message.UserId, NoTemplateValues, "documents", null, message.EventId, ct), ct);
}
