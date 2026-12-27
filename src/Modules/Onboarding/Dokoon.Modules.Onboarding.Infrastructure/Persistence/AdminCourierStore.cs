using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Onboarding.Application.Admin;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence;

public sealed class AdminCourierStore(OnboardingDbContext db) : IAdminCourierStore, IAdminCourierReviewStore, ICityCourierRoster
{
    public async Task<(IReadOnlyList<CourierAdminRecord> Items, int Count)> ListAsync(Guid? cityId, string? search,
        string? status, IReadOnlyCollection<Guid> onlineUsers, int skip, int take, CancellationToken ct)
    {
        var rows = ScopedRows(cityId, tracked: false);
        if (!string.IsNullOrEmpty(search))
        {
            var escaped = search.Replace("!", "!!", StringComparison.Ordinal)
                .Replace("%", "!%", StringComparison.Ordinal).Replace("_", "!_", StringComparison.Ordinal);
            var pattern = $"%{escaped}%";
            rows = rows.Where(row => EF.Functions.ILike(row.Courier.Name, pattern, "!"));
        }

        rows = status switch
        {
            "online" => rows.Where(row => row.Courier.Status == CourierStatus.Approved
                && row.WorkAllowed && onlineUsers.Contains(row.Courier.UserId)),
            "suspended" => rows.Where(row => row.Courier.Status == CourierStatus.Suspended),
            "active" => rows.Where(row => row.Courier.Status == CourierStatus.Approved),
            _ => rows,
        };
        var count = await rows.CountAsync(ct);
        var items = await rows.OrderBy(row => row.Courier.Name).ThenBy(row => row.Courier.Id)
            .Skip(skip).Take(take)
            .Select(row => new CourierAdminRecord(row.Courier, row.CityId, row.WorkAllowed)).ToArrayAsync(ct);
        return (items, count);
    }

    public async Task<IReadOnlyList<Guid>> ApprovedUserIdsAsync(Guid cityId, CancellationToken ct)
        => await ScopedRows(cityId, tracked: false)
            .Where(row => row.Courier.Status == CourierStatus.Approved && row.WorkAllowed)
            .Select(row => row.Courier.UserId).ToArrayAsync(ct);

    public Task<CourierAdminRecord?> GetAsync(Guid id, Guid? scopedCityId, bool tracked, CancellationToken ct)
        => ScopedRows(scopedCityId, tracked).Where(row => row.Courier.Id == id)
            .Select(row => new CourierAdminRecord(row.Courier, row.CityId, row.WorkAllowed)).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<PartnerDocument>> DocumentsAsync(Guid userId, CancellationToken ct)
        => await db.PartnerDocuments.AsNoTracking()
            .Where(row => row.OwnerUserId == userId && row.Kind == DocumentOwner.Courier)
            .OrderBy(row => row.SubmittedAt).ToArrayAsync(ct);

    public async Task<(IReadOnlyList<Domain.Courier> Items, int Total)> PendingPageAsync(
        Guid? cityId, int skip, int take, CancellationToken ct)
    {
        var query = db.Couriers.AsNoTracking().Where(row => row.Status == CourierStatus.Pending
            && row.FleetId == null && (cityId == null || row.CityId == cityId));
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).Skip(skip).Take(take).ToArrayAsync(ct);
        return (rows, total);
    }

    public Task<Domain.Courier?> PendingAsync(Guid id, Guid? cityId, CancellationToken ct)
        => db.Couriers.SingleOrDefaultAsync(row => row.Id == id && row.Status == CourierStatus.Pending
            && row.FleetId == null && (cityId == null || row.CityId == cityId), ct);

    public async Task<(int Total, IReadOnlyList<Domain.Courier> Rows)> RegistrationPageAsync(Guid? cityId,
        CourierStatus status, string? search, int skip, int take, CancellationToken ct)
    {
        var rows = Registrations(cityId).AsNoTracking().Where(courier => courier.Status == status
            || (status == CourierStatus.Approved && courier.Status == CourierStatus.Suspended));
        if (!string.IsNullOrEmpty(search))
        {
            var escaped = search.Replace("!", "!!", StringComparison.Ordinal)
                .Replace("%", "!%", StringComparison.Ordinal).Replace("_", "!_", StringComparison.Ordinal);
            rows = rows.Where(courier => EF.Functions.ILike(courier.Name, $"%{escaped}%", "!"));
        }

        var total = await rows.CountAsync(ct);
        var page = await rows.OrderByDescending(courier => courier.CreatedAt).ThenByDescending(courier => courier.Id)
            .Skip(skip).Take(take).ToArrayAsync(ct);
        return (total, page);
    }

    public Task<Domain.Courier?> FindRegistrationAsync(Guid id, Guid? cityId, bool tracked, CancellationToken ct)
    {
        var rows = Registrations(cityId);
        return (tracked ? rows : rows.AsNoTracking()).SingleOrDefaultAsync(courier => courier.Id == id, ct);
    }

    private IQueryable<Domain.Courier> Registrations(Guid? cityId)
        => db.Couriers.Where(courier => courier.FleetId == null && (cityId == null || courier.CityId == cityId));

    public Task<PartnerDocument?> DocumentAsync(Guid userId, Guid documentId, CancellationToken ct)
        => db.PartnerDocuments.SingleOrDefaultAsync(row => row.Id == documentId && row.OwnerUserId == userId
            && row.Kind == DocumentOwner.Courier, ct);

    public Task<bool> FleetManagerExistsAsync(Guid managerUserId, CancellationToken ct)
        => db.Fleets.AnyAsync(row => row.ManagerUserId == managerUserId, ct);

    public Task<Fleet?> FindFleetAsync(Guid id, Guid? cityId, CancellationToken ct)
        => db.Fleets.SingleOrDefaultAsync(fleet => fleet.Id == id && (cityId == null || fleet.CityId == cityId), ct);

    public async Task<IReadOnlyList<Fleet>> FleetPageAsync(Guid? cityId, CursorPosition? cursor, int take, CancellationToken ct)
    {
        var query = db.Fleets.AsNoTracking()
            .Where(fleet => fleet.CityId != null && (cityId == null || fleet.CityId == cityId));
        if (cursor is { } position)
        {
            query = query.Where(fleet => fleet.CreatedAt > position.SortKey
                || (fleet.CreatedAt == position.SortKey && fleet.Id.CompareTo(position.Id) > 0));
        }

        return await query.OrderBy(fleet => fleet.CreatedAt).ThenBy(fleet => fleet.Id).Take(take).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<ExpiringCourierDocumentRow>> DocumentExpirationPageAsync(Guid? cityId, DateOnly today,
        DateOnly through, CursorPosition? cursor, int take, CancellationToken ct)
    {
        var query = from document in db.PartnerDocuments.AsNoTracking()
                    join courier in db.Couriers.AsNoTracking() on document.OwnerUserId equals courier.UserId
                    where document.Kind == DocumentOwner.Courier && document.Status == PartnerDocumentStatus.Approved
                        && courier.FleetId == null && courier.CityId != null && (cityId == null || courier.CityId == cityId)
                        && document.ExpiresAt >= today && document.ExpiresAt <= through
                    select new { Document = document, CourierId = courier.Id };
        if (cursor is { } position)
        {
            var date = DateOnly.FromDateTime(position.SortKey.UtcDateTime);
            query = query.Where(row => row.Document.ExpiresAt > date
                || (row.Document.ExpiresAt == date && row.Document.Id.CompareTo(position.Id) > 0));
        }

        return await query.OrderBy(row => row.Document.ExpiresAt).ThenBy(row => row.Document.Id).Take(take)
            .Select(row => new ExpiringCourierDocumentRow(row.Document.Id, row.CourierId, row.Document.DocTypeId,
                row.Document.ExpiresAt!.Value)).ToArrayAsync(ct);
    }

    public void AddFleet(Fleet fleet) => db.Fleets.Add(fleet);

    private IQueryable<CourierRow> ScopedRows(Guid? cityId, bool tracked)
    {
        var couriers = tracked ? db.Couriers : db.Couriers.AsNoTracking();
        var rows = from courier in couriers
                   join fleet in db.Fleets on courier.FleetId equals (Guid?)fleet.Id into fleets
                   from fleet in fleets.DefaultIfEmpty()
                   where courier.Status == CourierStatus.Approved || courier.Status == CourierStatus.Suspended
                   let authoritativeCity = courier.FleetId == null ? courier.CityId : fleet!.CityId
                   where cityId == null || authoritativeCity == cityId
                   select new CourierRow
                   {
                       Courier = courier,
                       CityId = authoritativeCity,
                       WorkAllowed = courier.FleetId == null || (courier.IsActiveInFleet && fleet!.Status == FleetStatus.Active),
                   };
        return rows;
    }

    private sealed class CourierRow
    {
        public required Domain.Courier Courier { get; init; }
        public Guid? CityId { get; init; }
        public bool WorkAllowed { get; init; }
    }
}
