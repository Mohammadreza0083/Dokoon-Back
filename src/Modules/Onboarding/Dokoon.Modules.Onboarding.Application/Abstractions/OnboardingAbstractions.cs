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
    Task<Courier?> FindByIdAsync(Guid id, CancellationToken ct);
    Task<int> CountForFleetAsync(Guid fleetId, CancellationToken ct);
    Task<int> CountActiveForFleetAsync(Guid fleetId, CancellationToken ct);
    Task<IReadOnlyList<Courier>> ListForFleetAsync(
        Guid fleetId, Dokoon.BuildingBlocks.Application.Paging.CursorPosition? after, bool? active, int limit, CancellationToken ct);
    void Add(Courier courier);
}

/// <summary>Fleets, one per manager.</summary>
public interface IFleets
{
    Task<Fleet?> FindAsync(Guid fleetId, CancellationToken ct);
    Task<Fleet?> FindByManagerAsync(Guid managerUserId, CancellationToken ct);
    void Add(Fleet fleet);
}

/// <summary>Sheba change requests; at most one Pending per user and kind.</summary>
public interface IShebaChangeRequests
{
    Task<bool> HasPendingAsync(Guid userId, DocumentOwner kind, CancellationToken ct);
    void Add(ShebaChangeRequest request);
}
