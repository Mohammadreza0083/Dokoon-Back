using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Notifications.Application.Inbox;
using Dokoon.Modules.Notifications.Domain;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationInbox(NotificationsDbContext db) : INotificationInbox
{
    public async Task<IReadOnlyList<Notification>> ListAsync(string audience, Guid recipientId, CursorPosition? cursor, int limit, CancellationToken ct)
    {
        var rows = OwnedBy(audience, recipientId).AsNoTracking();
        if (cursor is { } position)
        {
            rows = rows.Where(row => row.CreatedAt < position.SortKey
                || (row.CreatedAt == position.SortKey && row.Id.CompareTo(position.Id) < 0));
        }

        return await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).Take(limit).ToListAsync(ct);
    }

    public async Task MarkReadAsync(string audience, Guid recipientId, IReadOnlyList<Guid>? ids, DateTimeOffset now, CancellationToken ct)
    {
        var rows = OwnedBy(audience, recipientId).Where(row => row.ReadAt == null);
        if (ids is not null)
        {
            rows = rows.Where(row => ids.Contains(row.Id));
        }

        await rows.ExecuteUpdateAsync(update => update.SetProperty(row => row.ReadAt, now), ct);
    }

    private IQueryable<Notification> OwnedBy(string audience, Guid recipientId)
        => db.Notifications.Where(row => row.Audience == audience && row.RecipientId == recipientId);
}
