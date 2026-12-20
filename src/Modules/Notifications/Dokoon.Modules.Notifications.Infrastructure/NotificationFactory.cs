using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed class NotificationFactory(NotificationsDbContext db, INotificationTemplates templates, TimeProvider clock) : INotificationFactory
{
    public async Task CreateAsync(string kind, string audience, Guid recipientId, IReadOnlyDictionary<string, string> values,
        string? targetScreen, Guid? targetId, Guid sourceEventId, CancellationToken ct, long? refundAmountToman = null)
    {
        var template = templates.Get(kind);
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;

        // Serialize creation for one source event, including independent calls to the factory.
        // The unique index also enforces the invariant at the database boundary.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({sourceEventId.ToString("D")}, 0))", ct);
        if (!await db.Notifications.AnyAsync(row => row.SourceEventId == sourceEventId && row.Kind == kind, ct))
        {
            var notification = Notification.Create(audience, recipientId, kind,
                templates.Render(template.Title, values), templates.Render(template.Body, values),
                targetScreen, targetId, sourceEventId, clock.GetUtcNow());
            if (refundAmountToman is { } amount)
            {
                notification.RecordRefundAmount(amount);
            }

            db.Notifications.Add(notification);
            await db.SaveChangesAsync(ct);
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }
    }
}
