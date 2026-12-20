using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed partial class NotificationDispatcher(NotificationsDbContext db, PushTargetsResolver targets,
    ICustomerNotificationPreferences preferences, RestaurantRealtimeNotifier realtime, ISmsNotifier sms,
    IEnumerable<IPushSender> senders, ILogger<NotificationDispatcher> logger) : IIntegrationEventConsumer<NotificationCreated>
{
    public async Task HandleAsync(NotificationCreated message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        var notification = await db.Notifications.AsNoTracking().SingleOrDefaultAsync(row => row.Id == message.NotificationId, ct);
        if (notification is null)
        {
            return;
        }

        var failed = false;
        if (notification.Audience == NotificationAudience.Restaurant)
        {
            failed |= await DeliverAsync(notification.Id, "realtime", "realtime", async () =>
            {
                try
                {
                    await realtime.PublishAsync(notification, ct);
                    return Delivery.Sent;
                }
                catch (RedisException)
                {
                    return Delivery.Failed;
                }
            }, ct);
        }

        if (HasPush(notification))
        {
            failed |= await SendPushAsync(notification, ct);
        }

        if (await sms.ResolveAsync(notification, ct) is { } recipient)
        {
            failed |= await DeliverAsync(notification.Id, "sms", recipient.Hash,
                async () => await sms.SendAsync(recipient, ct) == PushOutcome.Sent ? Delivery.Sent : Delivery.Failed, ct);
        }

        if (failed)
        {
            throw new InvalidOperationException("One or more notification deliveries need retry.");
        }
    }

    private async Task<bool> SendPushAsync(Notification notification, CancellationToken ct)
    {
        if (notification.Audience == NotificationAudience.Customer
            && !await preferences.OrdersEnabledAsync(notification.RecipientId, ct))
        {
            return await DeliverAsync(notification.Id, "push", "preferences", () => Task.FromResult(Delivery.Skipped), ct);
        }

        var suppressed = await db.Deliveries.AnyAsync(row => row.NotificationId == notification.Id &&
            row.Channel == "push" && row.TargetHash == "preferences" && row.Status == Delivery.Skipped, ct);
        if (suppressed)
        {
            return false;
        }

        var message = new PushMessage(notification.Title, notification.Body, notification.TargetScreen,
            notification.TargetId, notification.Id)
        { HighUrgency = notification.Kind == NotificationKinds.RestaurantNewOrder };
        var failed = false;
        foreach (var target in await targets.ResolveAsync(notification, ct))
        {
            var sender = senders.FirstOrDefault(candidate => candidate.Channel == target.Channel);
            failed |= await DeliverAsync(notification.Id, target.Channel, target.TokenHash,
                () => SendToTargetAsync(notification, target, sender, message, ct), ct);
        }

        return failed;
    }

    private async Task<string> SendToTargetAsync(Notification notification, PushTarget target, IPushSender? sender,
        PushMessage message, CancellationToken ct)
    {
        if (sender is not { Enabled: true })
        {
            return Delivery.Skipped;
        }

        var outcome = await sender.SendAsync(target.Token, message, ct);
        if (outcome == PushOutcome.TokenGone)
        {
            await targets.RemoveAsync(notification, target.TokenHash, ct);
        }

        return outcome switch
        {
            PushOutcome.Sent => Delivery.Sent,
            PushOutcome.TokenGone => Delivery.Skipped,
            _ => Delivery.Failed,
        };
    }

    private async Task<bool> DeliverAsync(Guid notification, string channel, string hash,
        Func<Task<string>> send, CancellationToken ct)
    {
        var delivery = await db.Deliveries.FindAsync([notification, channel, hash], ct);
        if (delivery?.Status is Delivery.Sent or Delivery.Skipped)
        {
            return false;
        }

        var status = await send();
        if (delivery is null)
        {
            delivery = Delivery.For(notification, channel, hash);
            db.Deliveries.Add(delivery);
        }

        delivery.Record(status);
        await db.SaveChangesAsync(ct);
        if (delivery.Status == Delivery.Failed && delivery.Attempts == OutboxProcessor.MaxAttempts)
        {
            LogExhausted(logger, notification, channel);
        }

        return delivery.Status == Delivery.Failed;
    }

    private static bool HasPush(Notification notification) => notification.Audience switch
    {
        NotificationAudience.Customer => notification.Kind is NotificationKinds.OrderAccepted or NotificationKinds.OrderReadyPickup
            or NotificationKinds.OrderOnTheWay or NotificationKinds.OrderDelivered or NotificationKinds.OrderRejected
            or NotificationKinds.OrderCanceledByRestaurant or NotificationKinds.OrderExpired or NotificationKinds.PaymentRefunded,
        NotificationAudience.Restaurant => notification.Kind is NotificationKinds.RestaurantNewOrder or NotificationKinds.RestaurantOrderCanceled,
        _ => false,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Notification {NotificationId} exhausted delivery attempts on {Channel}.")]
    private static partial void LogExhausted(ILogger logger, Guid notificationId, string channel);
}
