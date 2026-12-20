using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.Modules.Notifications.Infrastructure.Push;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed class PushTargetsResolver(IPushDeviceDirectory devices, NotificationsDbContext db,
    NotificationTargetProtector protector)
{
    public async Task<IReadOnlyList<PushTarget>> ResolveAsync(Notification notification, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (notification.Audience == NotificationAudience.Customer)
        {
            return await devices.ForUserAsync(notification.RecipientId, ct);
        }

        var rows = await db.PushSubscriptions.AsNoTracking()
            .Where(row => row.RestaurantId == notification.RecipientId).ToListAsync(ct);
        return rows.Select(row => new PushTarget(row.Channel, row.TokenHash, protector.Unprotect(row.ProtectedToken))).ToArray();
    }

    public async Task RemoveAsync(Notification notification, string hash, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (notification.Audience == NotificationAudience.Customer)
        {
            await devices.RemoveAsync(hash, ct);
            return;
        }

        await db.PushSubscriptions.Where(row => row.RestaurantId == notification.RecipientId && row.TokenHash == hash)
            .ExecuteDeleteAsync(ct);
    }
}
