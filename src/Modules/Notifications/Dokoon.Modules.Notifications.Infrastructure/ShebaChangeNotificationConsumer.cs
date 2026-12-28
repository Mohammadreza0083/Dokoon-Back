using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Onboarding.Contracts;

namespace Dokoon.Modules.Notifications.Infrastructure;

/// <summary>Tells the applicant why a Sheba change was rejected. An approval sends nothing.</summary>
public sealed class ShebaChangeNotificationConsumer(NotificationConsumption notifications, INotificationFactory factory)
    : IIntegrationEventConsumer<ShebaChangeDecided>
{
    public Task HandleAsync(ShebaChangeDecided message, CancellationToken ct)
        => message.Approved
            ? Task.CompletedTask
            : notifications.OnceAsync(message.EventId, nameof(ShebaChangeNotificationConsumer),
                () => factory.CreateAsync(NotificationKinds.ShebaChangeRejected, NotificationAudience.Partner, message.UserId,
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["reason"] = message.Reason }, null, null,
                    message.EventId, ct), ct);
}
