using System.Text.Json;
using System.Text.RegularExpressions;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Infrastructure.Admins;

public sealed partial class AdminAuditReportStore(IdentityDbContext db, IOptions<AdminPanelOptions> options)
    : IAdminAuditReportStore, IAdminActorNames
{
    private const int FacetLimit = 500;
    private const string ActionPattern = "^[A-Z_]{1,40}$";
    private const string Unclassified = "UNCLASSIFIED";
    private const string Unattributed = "unattributed";

    public Task<Guid?> ResolveAdminIdAsync(Guid userId, CancellationToken ct)
        => (from user in db.Users
            join admin in db.AdminUsers on user.Phone equals admin.Phone
            where user.Id == userId
            select (Guid?)admin.Id).SingleOrDefaultAsync(ct);

    public async Task<string> DisplayNameAsync(Guid userId, CancellationToken ct)
    {
        var adminId = await ResolveAdminIdAsync(userId, ct) ?? userId;
        return Actor(adminId, await StoredNamesAsync(ct)).Name;
    }

    public async Task<AdminAuditPage> ListAsync(ListAdminAuditQuery query, DateTimeOffset? fromUtc, DateTimeOffset? untilUtc, CancellationToken ct)
    {
        var source = Rows();
        if (fromUtc is { } from)
        {
            source = source.Where(row => row.At >= from);
        }

        if (untilUtc is { } until)
        {
            source = source.Where(row => row.At < until);
        }

        if (query.Actor is { Length: > 0 } actor)
        {
            if (actor == Unattributed)
            {
                source = source.Where(row => row.ActorId == null);
            }
            else if (Guid.TryParse(actor, out var actorId))
            {
                source = source.Where(row => row.ActorId == actorId);
            }
            else
            {
                return new AdminAuditPage(query.Page, query.PageSize, 0, []);
            }
        }

        if (query.Action is not null)
        {
            source = query.Action == Unclassified
                ? source.Where(row => row.Action == Unclassified || !Regex.IsMatch(row.Action, ActionPattern))
                : source.Where(row => row.Action == query.Action);
        }

        var total = await source.CountAsync(ct);
        var items = await source.OrderByDescending(row => row.At).ThenByDescending(row => row.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToArrayAsync(ct);
        var names = await StoredNamesAsync(ct);
        return new AdminAuditPage(query.Page, query.PageSize, total, items.Select(row => Map(row, names)).ToArray());
    }

    public async Task<AdminAuditFacets> FacetsAsync(CancellationToken ct)
    {
        var actors = await Rows().Select(row => row.ActorId).Distinct().Order().Take(FacetLimit).ToArrayAsync(ct);
        var actions = await Rows().Select(row => Regex.IsMatch(row.Action, ActionPattern) ? row.Action : Unclassified)
            .Distinct().Order().Take(FacetLimit).ToArrayAsync(ct);
        var names = await StoredNamesAsync(ct);
        return new AdminAuditFacets(actors.Select(id => Actor(id, names)).ToArray(),
            actions.Select(code => new AdminAuditAction(code, AdminAuditLabels.For(code) ?? code)).ToArray());
    }

    private Task<Dictionary<Guid, string>> StoredNamesAsync(CancellationToken ct)
        => db.AdminUsers.AsNoTracking().Where(admin => admin.DisplayName != null)
            .ToDictionaryAsync(admin => admin.Id, admin => admin.DisplayName!, ct);

    private IQueryable<AuditRow> Rows()
        // Identity auth records the admin-account ID; API callers normally record the session-user ID.
        // Resolve both to the same public facet without returning the phone used by the Identity join.
        => from entry in db.AuditEntries.AsNoTracking()
           join user in db.Users on entry.ActorId equals (Guid?)user.Id into users
           from linkedUser in users.DefaultIfEmpty()
           join admin in db.AdminUsers on linkedUser!.Phone equals admin.Phone into admins
           from linkedAdmin in admins.DefaultIfEmpty()
           select new AuditRow
           {
               Id = entry.Id,
               At = entry.OccurredAt,
               ActorId = linkedAdmin == null ? entry.ActorId : linkedAdmin.Id,
               Action = entry.Action.ToUpper().Replace(".", "_").Replace("-", "_"),
               TargetType = entry.TargetType,
               TargetId = entry.TargetId,
               Details = entry.Details,
           };

    private AdminAuditItem Map(AuditRow row, IReadOnlyDictionary<Guid, string> names)
    {
        var action = ActionCode().IsMatch(row.Action) ? row.Action : Unclassified;
        var target = string.Empty;
        AdminExportAuditDetails? export = null;
        if (row.TargetType == "list" && AdminExportAuditLists.Access(row.TargetId) is not null
            && action is "EXPORT" or "EXPORT_SERVED")
        {
            target = $"list:{row.TargetId}";
            export = ExportDetails(row.Details);
        }
        else if (Guid.TryParse(row.TargetId, out var id))
        {
            target = row.TargetType is { } kind && TargetKind().IsMatch(kind) ? $"{kind}:{id}" : id.ToString();
        }

        var ip = export is { Ip.Length: > 0 } ? AdminAuditPrivacy.MaskIp(export.Ip.Split('/')[0]) : string.Empty;
        var cityChange = row.TargetType == "city" && action is "CITY_SETTINGS_CREATED" or "CITY_SETTINGS_UPDATED"
            ? ReadDetails<AdminCitySettingsAudit>(row.Details) : null;
        var statusChange = row.TargetType == "admin" && action == "ADMIN_STATUS_CHANGED"
            ? ReadDetails<AdminAccountStatusAudit>(row.Details) : null;
        if (statusChange is not null)
        {
            ip = AdminAuditPrivacy.MaskIp(statusChange.Ip.Split('/')[0]);
        }

        var shebaChange = row.TargetType == "sheba-request" ? ReadDetails<ShebaChangeAudit>(row.Details) : null;
        object? before = (object?)cityChange?.Before ?? (object?)statusChange?.Before ?? shebaChange?.Before;
        object? after = export is null
            ? (object?)cityChange?.After ?? (object?)statusChange?.After ?? shebaChange?.After
            : new { export.CityId, export.ReportedRows };
        return new AdminAuditItem(row.Id, row.At, Actor(row.ActorId, names), action, target, ip, AdminAuditLabels.For(action), before, after);
    }

    private static AdminExportAuditDetails? ExportDetails(string? details)
    {
        var value = ReadDetails<AdminExportAuditDetails>(details);
        return value is { ReportedRows: >= 0 and <= AdminExportAuditLists.MaximumReportedRows } ? value : null;
    }

    private static T? ReadDetails<T>(string? details) where T : class
    {
        if (string.IsNullOrEmpty(details))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(details);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private AdminAuditActor Actor(Guid? id, IReadOnlyDictionary<Guid, string> names)
    {
        if (id is null)
        {
            return new AdminAuditActor(Unattributed, "\u0628\u062F\u0648\u0646 \u0627\u0646\u062A\u0633\u0627\u0628");
        }

        var key = id.Value.ToString();
        var name = options.Value.Assignments.TryGetValue(key, out var config)
            ? config.Name.Trim()
            : names.GetValueOrDefault(id.Value, string.Empty);
        return new AdminAuditActor(key, name is { Length: > 0 and <= 120 } && !name.Contains('@')
            && name.Count(char.IsDigit) < 7 && name[0] is not ('=' or '+' or '-') ? name : key);
    }

    [GeneratedRegex("\\A[A-Z_]{1,40}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex ActionCode();

    [GeneratedRegex("\\A[a-z][a-z-]{0,39}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetKind();

    private sealed class AuditRow
    {
        public Guid Id { get; init; }
        public DateTimeOffset At { get; init; }
        public Guid? ActorId { get; init; }
        public required string Action { get; init; }
        public string? TargetType { get; init; }
        public string? TargetId { get; init; }
        public string? Details { get; init; }
    }
}
