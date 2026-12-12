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

    public void Add(Courier courier) => db.Couriers.Add(courier);
}
