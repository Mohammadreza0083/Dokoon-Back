using System.Text.Json;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Identity.Infrastructure.Admins;

/// <summary>
/// Appends one audit row for another module's admin action. It saves on its own because the
/// caller's transaction belongs to a different schema and cannot carry this row.
/// </summary>
public sealed class AdminAuditLog(IdentityDbContext db, TimeProvider clock) : IAdminAuditLog
{
    public async Task WriteAsync(Guid adminUserId, string action, string subjectId, CancellationToken ct)
    {
        db.AuditEntries.Add(AuditEntry.Record(adminUserId, action, null, subjectId, null, clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> HasAdminStatusChangedSinceAsync(Guid adminUserId, DateTimeOffset since, CancellationToken ct)
    {
        var adminId = await (from user in db.Users
                             join admin in db.AdminUsers on user.Phone equals admin.Phone
                             where user.Id == adminUserId && user.Status == UserStatus.Active && admin.IsActive
                             select (Guid?)admin.Id).SingleOrDefaultAsync(ct);
        if (adminId is not { } id)
        {
            return true;
        }

        var target = id.ToString("D");
        return await db.AuditEntries.AnyAsync(row => row.Action == AuditActions.AdminStatusChanged
            && row.TargetType == "admin" && row.TargetId == target && row.OccurredAt >= since, ct);
    }

    public async Task WriteExportServedAsync(Guid adminUserId, string list, Guid? cityId, int rows, string? remoteIp, CancellationToken ct)
    {
        var details = new AdminExportAuditDetails(cityId, rows, AdminAuditPrivacy.MaskIp(remoteIp));
        db.AuditEntries.Add(AuditEntry.Record(adminUserId, AdminExportAuditLists.ExportServedAction,
            "list", list, JsonSerializer.Serialize(details), clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
    }

    public async Task WriteCitySettingsAsync(Guid adminUserId, Guid cityId, AdminCitySettingsAudit change, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(change);
        db.AuditEntries.Add(AuditEntry.Record(adminUserId, change.Before is null ? "city.settings.created" : "city.settings.updated",
            "city", cityId.ToString(), JsonSerializer.Serialize(change), clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
    }
}
