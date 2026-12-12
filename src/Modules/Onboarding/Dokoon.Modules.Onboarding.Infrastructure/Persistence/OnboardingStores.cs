using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Domain;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence;

/// <summary>See <see cref="IRestaurantApplications"/>: one registration per manager, reused after a rejection.</summary>
public sealed class RestaurantApplications(OnboardingDbContext db) : IRestaurantApplications
{
    public Task<RestaurantApplication?> FindAsync(Guid managerUserId, CancellationToken ct)
        => db.RestaurantApplications.SingleOrDefaultAsync(row => row.ManagerUserId == managerUserId, ct);

    public void Add(RestaurantApplication application) => db.RestaurantApplications.Add(application);
}

/// <summary>See <see cref="IPartnerDocuments"/>: the unique index keeps one row per owner, kind and type.</summary>
public sealed class PartnerDocuments(OnboardingDbContext db) : IPartnerDocuments
{
    public Task<PartnerDocument?> FindAsync(Guid ownerUserId, DocumentOwner kind, Guid docTypeId, CancellationToken ct)
        => db.PartnerDocuments.SingleOrDefaultAsync(
            row => row.OwnerUserId == ownerUserId && row.Kind == kind && row.DocTypeId == docTypeId, ct);

    public async Task<IReadOnlySet<Guid>> UploadedDocTypeIdsAsync(Guid ownerUserId, DocumentOwner kind, CancellationToken ct)
    {
        var ids = await db.PartnerDocuments.AsNoTracking()
            .Where(row => row.OwnerUserId == ownerUserId && row.Kind == kind
                && (row.Status == PartnerDocumentStatus.Waiting || row.Status == PartnerDocumentStatus.Approved))
            .Select(row => row.DocTypeId)
            .ToListAsync(ct);
        return ids.ToHashSet();
    }

    public async Task<IReadOnlyList<PartnerDocument>> ListAsync(Guid ownerUserId, DocumentOwner kind, CancellationToken ct)
        => await db.PartnerDocuments.AsNoTracking()
            .Where(row => row.OwnerUserId == ownerUserId && row.Kind == kind)
            .ToListAsync(ct);

    public void Add(PartnerDocument document) => db.PartnerDocuments.Add(document);
}

/// <summary>See <see cref="ICouriers"/>: one row per user.</summary>
public sealed class Couriers(OnboardingDbContext db) : ICouriers
{
    public Task<Courier?> FindAsync(Guid userId, CancellationToken ct)
        => db.Couriers.SingleOrDefaultAsync(row => row.UserId == userId, ct);

    public Task<Courier?> FindByIdAsync(Guid id, CancellationToken ct)
        => db.Couriers.SingleOrDefaultAsync(row => row.Id == id, ct);

    public Task<int> CountForFleetAsync(Guid fleetId, CancellationToken ct)
        => db.Couriers.CountAsync(row => row.FleetId == fleetId, ct);

    public Task<int> CountActiveForFleetAsync(Guid fleetId, CancellationToken ct)
        => db.Couriers.CountAsync(row => row.FleetId == fleetId && row.IsActiveInFleet, ct);

    public async Task<IReadOnlyList<Courier>> ListForFleetAsync(
        Guid fleetId, Dokoon.BuildingBlocks.Application.Paging.CursorPosition? after, bool? active, int limit, CancellationToken ct)
    {
        var query = db.Couriers.AsNoTracking().Where(row => row.FleetId == fleetId);
        if (active is not null)
        {
            query = query.Where(row => row.IsActiveInFleet == active.Value);
        }

        if (after is { } position)
        {
            query = query.Where(row =>
                row.CreatedAt < position.SortKey || (row.CreatedAt == position.SortKey && row.Id.CompareTo(position.Id) < 0));
        }

        return await query.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).Take(limit + 1).ToListAsync(ct);
    }

    public void Add(Courier courier) => db.Couriers.Add(courier);
}

/// <summary>See <see cref="IFleets"/>: one row per manager.</summary>
public sealed class Fleets(OnboardingDbContext db) : IFleets
{
    public Task<Fleet?> FindAsync(Guid fleetId, CancellationToken ct)
        => db.Fleets.SingleOrDefaultAsync(row => row.Id == fleetId, ct);

    public Task<Fleet?> FindByManagerAsync(Guid managerUserId, CancellationToken ct)
        => db.Fleets.SingleOrDefaultAsync(row => row.ManagerUserId == managerUserId, ct);

    public void Add(Fleet fleet) => db.Fleets.Add(fleet);
}

/// <summary>See <see cref="IShebaChangeRequests"/>.</summary>
public sealed class ShebaChangeRequests(OnboardingDbContext db) : IShebaChangeRequests
{
    public Task<bool> HasPendingAsync(Guid userId, DocumentOwner kind, CancellationToken ct)
        => db.ShebaChangeRequests.AnyAsync(row =>
            row.UserId == userId && row.Kind == kind && row.Status == ShebaChangeStatus.Pending, ct);

    public void Add(ShebaChangeRequest request) => db.ShebaChangeRequests.Add(request);
}
