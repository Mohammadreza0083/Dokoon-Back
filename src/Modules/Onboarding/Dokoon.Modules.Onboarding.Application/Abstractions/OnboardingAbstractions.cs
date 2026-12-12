using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Application.Abstractions;

/// <summary>Restaurant registrations, one per manager.</summary>
public interface IRestaurantApplications
{
    Task<RestaurantApplication?> FindAsync(Guid managerUserId, CancellationToken ct);
    void Add(RestaurantApplication application);
}

/// <summary>The partner documents of one owner: at most one live row per kind and document type.</summary>
public interface IPartnerDocuments
{
    Task<PartnerDocument?> FindAsync(Guid ownerUserId, DocumentOwner kind, Guid docTypeId, CancellationToken ct);

    Task<IReadOnlyList<PartnerDocument>> ListAsync(Guid ownerUserId, DocumentOwner kind, CancellationToken ct);

    /// <summary>Types with a live Waiting or Approved row; a rejected one needs action again.</summary>
    Task<IReadOnlySet<Guid>> UploadedDocTypeIdsAsync(Guid ownerUserId, DocumentOwner kind, CancellationToken ct);

    void Add(PartnerDocument document);
}

/// <summary>Couriers, one row per user (independent or fleet driver).</summary>
public interface ICouriers
{
    Task<Courier?> FindAsync(Guid userId, CancellationToken ct);
    void Add(Courier courier);
}
