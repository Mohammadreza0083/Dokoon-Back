using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Infrastructure.Admins;

public sealed class AdminAccountStore(IdentityDbContext db, IOptions<AdminPanelOptions> options,
    IAdminAuditReportStore audit, ICitySummaryDirectory? cityDirectory = null) : IAdminAccountStore
{
    // Like AdminPanelAccess: a host without the Geo module knows no city, so city accounts resolve to nothing.
    private Task<IReadOnlyList<CitySummary>> CitiesAsync(Guid? cityId, CancellationToken ct)
        => cityDirectory?.ListAsync(cityId, ct) ?? Task.FromResult<IReadOnlyList<CitySummary>>([]);

    public async Task<IReadOnlyList<AdminAccount>> ListAsync(CancellationToken ct)
    {
        var assignments = options.Value.Assignments.Keys.Select(Guid.Parse).ToArray();
        var admins = await db.AdminUsers.AsNoTracking().Where(admin => admin.PanelRole != null || assignments.Contains(admin.Id))
            .OrderBy(admin => admin.CreatedAt).ThenBy(admin => admin.Id).ToArrayAsync(ct);
        var lastLogin = await LastLoginsAsync(admins.Select(admin => admin.Id).ToArray(), ct);
        var directory = (await CitiesAsync(null, ct)).ToDictionary(city => city.Id);
        return admins.Select(admin => Map(admin, lastLogin, directory)).OfType<AdminAccount>().ToArray();
    }

    public async Task LockStatusChangesAsync(CancellationToken ct)
        => await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(172834, 2)", ct);

    public Task<Guid?> ResolveAdminIdAsync(Guid userId, CancellationToken ct) => audit.ResolveAdminIdAsync(userId, ct);

    public async Task<AdminAccount?> ProjectAsync(AdminUser admin, CancellationToken ct)
    {
        if (options.Value.AssignmentOf(admin) is not { } assignment)
        {
            return null;
        }

        var directory = assignment.CityId is { } cityId ? await CitiesAsync(cityId, ct) : [];
        return Map(admin, await LastLoginsAsync([admin.Id], ct), directory.ToDictionary(city => city.Id));
    }

    public bool IsConfiguredEmail(string email)
        => options.Value.Assignments.Values.Any(assignment => string.Equals(assignment.Email, email.Trim(), StringComparison.OrdinalIgnoreCase));

    public async Task<AdminWebCity?> FindCityAsync(Guid cityId, CancellationToken ct)
        => (await CitiesAsync(cityId, ct)).Select(city => new AdminWebCity(city.Id, city.Name, city.Active)).SingleOrDefault();

    public Task<bool> HasOtherActiveSuperAsync(Guid adminId, CancellationToken ct)
    {
        var configured = options.Value.Assignments.Keys.Select(Guid.Parse).ToArray();
        var superIds = options.Value.Assignments.Where(entry => entry.Value is { Role: AdminRoles.Super, CityId: null })
            .Select(entry => Guid.Parse(entry.Key)).ToArray();
        return db.AdminUsers.AnyAsync(admin => admin.Id != adminId && admin.IsActive && (superIds.Contains(admin.Id) ||
            (admin.PanelRole == AdminRoles.Super && !configured.Contains(admin.Id))), ct);
    }

    public async Task RevokeAdminSessionsAsync(string canonicalPhone, DateTimeOffset at, CancellationToken ct)
    {
        var audience = Audience.Admin.ToClaim();
        await db.Database.ExecuteSqlAsync($"""
            UPDATE identity.sessions AS sessions
            SET revoked_at = {at.ToUniversalTime()}, revoke_reason = {"admin_status_disabled"}
            FROM identity.users AS users
            WHERE sessions.user_id = users.id AND users.phone = {canonicalPhone}
              AND sessions.audience = {audience} AND sessions.revoked_at IS NULL
            """, ct);
    }

    private async Task<Dictionary<Guid, DateTimeOffset>> LastLoginsAsync(Guid[] adminIds, CancellationToken ct)
    {
        var targetIds = adminIds.Select(id => id.ToString()).ToArray();
        var signIns = await db.AuditEntries.AsNoTracking()
            .Where(entry => entry.ActorId.HasValue && adminIds.Contains(entry.ActorId.Value) &&
                entry.Action == AuditActions.AdminSignedIn && entry.TargetType == "admin" && targetIds.Contains(entry.TargetId))
            .GroupBy(entry => new { entry.ActorId, entry.TargetId })
            .Select(entries => new { entries.Key.ActorId, entries.Key.TargetId, At = entries.Max(entry => entry.OccurredAt) })
            .ToArrayAsync(ct);
        return signIns.Where(row => row.ActorId!.Value.ToString() == row.TargetId)
            .ToDictionary(row => row.ActorId!.Value, row => row.At);
    }

    private AdminAccount? Map(AdminUser admin, Dictionary<Guid, DateTimeOffset> lastLogin,
        Dictionary<Guid, CitySummary> directory)
    {
        if (options.Value.AssignmentOf(admin) is not { } assignment)
        {
            return null;
        }

        AdminWebCity? city = null;
        if (assignment.CityId is { } cityId)
        {
            if (!directory.TryGetValue(cityId, out var configured))
            {
                return null;
            }

            city = new AdminWebCity(configured.Id, configured.Name, configured.Active);
        }

        var phone = admin.Phone;
        var mobile = phone.StartsWith("+98", StringComparison.Ordinal) ? "0" + phone[3..] : phone;
        var masked = mobile.Length == 11 ? mobile[..4] + "***" + mobile[^4..] : "****";
        return new AdminAccount(admin.Id, assignment.Name, masked, assignment.Email, assignment.Role, city, admin.IsActive,
            lastLogin.TryGetValue(admin.Id, out var at) ? at : null);
    }
}
