using Dokoon.Modules.Dispatch.Domain.Jobs;

namespace Dokoon.Modules.Dispatch.Application.Abstractions;

/// <summary>The outcome of the atomic accept: exactly one courier can win a job.</summary>
public enum AssignOutcome { Assigned, Unavailable, Busy }

public interface IDeliveryJobStore
{
    Task<DeliveryJob?> GetAsync(Guid orderId, CancellationToken ct);
    Task<DeliveryJob?> GetByIdAsync(Guid jobId, CancellationToken ct);
    Task<DeliveryJob?> LockByOfferIdAsync(Guid offerId, CancellationToken ct);
    Task<DeliveryOffer?> GetOfferAsync(Guid offerId, CancellationToken ct);
    Task<DeliveryJob?> GetAssignedForCourierAsync(Guid courierUserId, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListOfferingIdsAsync(DateTimeOffset now, CancellationToken ct);
    Task<IReadOnlyList<DeliveryOffer>> ListPendingForCourierAsync(Guid courierUserId, DateTimeOffset now, CancellationToken ct);

    /// <summary>Revokes every pending offer of a courier who went offline; returns their ids.</summary>
    Task<IReadOnlyList<Guid>> RevokePendingForCourierAsync(Guid courierUserId, DateTimeOffset now, CancellationToken ct);

    Task<DeliveryJob?> LockForCourierAsync(Guid orderId, Guid courierUserId, CancellationToken ct, bool includeDelivered = false);
    Task<bool> HasRecentUnreachableAsync(Guid jobId, DateTimeOffset after, CancellationToken ct);
    void Add(DeliveryIssue issue);
    void Add(DeliveryJob job);

    /// <summary>
    /// Claims the job with one conditional UPDATE; a taken job is Unavailable and a courier who
    /// already holds another assigned job is Busy (the partial unique index decides).
    /// </summary>
    Task<AssignOutcome> TryAssignAsync(Guid jobId, Guid courierUserId, DateTimeOffset now, CancellationToken ct);

    Task SaveAsync(CancellationToken ct);
}
