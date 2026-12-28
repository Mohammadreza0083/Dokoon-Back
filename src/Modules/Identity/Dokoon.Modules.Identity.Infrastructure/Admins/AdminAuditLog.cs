using System.Text.Json;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;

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
