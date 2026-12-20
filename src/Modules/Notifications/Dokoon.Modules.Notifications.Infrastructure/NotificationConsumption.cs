using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed partial class NotificationConsumption(NotificationsDbContext db, InboxGuard<NotificationsDbContext> inbox,
    IOrderNotificationInfo orders, INotificationFactory factory, ILogger<NotificationConsumption> logger)
{
    public async Task OnceAsync(Guid eventId, string consumer, Func<Task> process, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await inbox.TryMarkProcessedAsync(eventId, consumer, ct))
        {
            await process();
            await transaction.CommitAsync(ct);
        }
    }

    public Task ForOrderAsync(Guid eventId, Guid orderId, string consumer, Func<OrderNotificationInfo, Task> process, CancellationToken ct)
        => OnceAsync(eventId, consumer, async () =>
        {
            var order = await orders.GetAsync(orderId, ct);
            if (order is null)
            {
                LogOrderMissing(orderId, eventId);
                return;
            }

            await process(order);
        }, ct);

    public Task CreateForOrderAsync(OrderNotificationInfo order, Guid eventId, string kind, string audience,
        CancellationToken ct, string target = "order", long? amount = null)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["number"] = order.Number,
            ["restaurant"] = order.RestaurantName,
        };
        if (amount is { } toman)
        {
            values["amount"] = PersianText.FormatToman(toman);
        }

        var recipient = audience == NotificationAudience.Restaurant ? order.RestaurantId : order.CustomerUserId;
        return factory.CreateAsync(kind, audience, recipient, values, target, order.OrderId, eventId, ct, amount);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} could not be found for notification source event {EventId}")]
    private partial void LogOrderMissing(Guid orderId, Guid eventId);
}
