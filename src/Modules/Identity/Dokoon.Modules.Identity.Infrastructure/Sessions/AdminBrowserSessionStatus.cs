using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

internal sealed class AdminBrowserSessionStatus(IdentityDbContext db, TimeProvider clock) : IAdminBrowserSessionStatus
{
    public Task<bool> IsActiveAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.Sessions.AnyAsync(session => session.Id == sessionId && session.UserId == userId
            && session.Audience == Audience.Admin && session.DeviceId == SessionPolicy.AdminBrowserDeviceId
            && session.RevokedAt == null && session.RotatedAt == null
            && session.AccessExpiresAt > now && session.RefreshExpiresAt > now, ct);
    }
}
