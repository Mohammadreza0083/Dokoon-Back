using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Domain.Jobs;


public enum JobStatus { Offering, Assigned, Delivered, Canceled }

public enum DeliveryStage { ToRest, Pickup, ToCust, Handover }

public sealed record DeliveryOutcome(long Earn, bool CashMismatch);

/// <summary>
/// One delivery per order. The wave hands the order to several couriers at once and the first
/// accept wins; the order's own status stays in Ordering and is mirrored here for reads.
/// </summary>
public sealed class DeliveryJob : AggregateRoot<Guid>
{
    private readonly List<DeliveryOffer> _offers = [];

    private DeliveryJob() { }

    public Guid OrderId { get; private set; }
    public JobStatus Status { get; private set; }
    public DeliveryStage? Stage { get; private set; }
    public Guid? CourierUserId { get; private set; }
    public Guid? FleetId { get; private set; }
    public int Wave { get; private set; }
    public string OrderStatus { get; private set; } = string.Empty;
    public bool CashOrder { get; private set; }
    public long DueToman { get; private set; }
    public long EarnToman { get; private set; }
    public long? CashCollectedToman { get; private set; }
    public bool CashMismatch { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }
    public DateTimeOffset? AssignedAt { get; private set; }
    public DateTimeOffset? DeliveredAt { get; private set; }
    public DateTimeOffset? CanceledAt { get; private set; }
    public DateTimeOffset? StuckReportedAt { get; private set; }

    /// <summary>EF materializes the persisted offers here so wave and accept rules see them.</summary>
    public ICollection<DeliveryOffer> Offers => _offers;

    public static DeliveryJob Open(Guid orderId, bool cashOrder, long dueToman, long earnToman, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(orderId, Guid.Empty);
        return new DeliveryJob
        {
            Id = Ids.New(),
            OrderId = orderId,
            Status = JobStatus.Offering,
            CashOrder = cashOrder,
            DueToman = dueToman,
            EarnToman = earnToman,
            OpenedAt = now,
        };
    }

    /// <summary>Opens the next wave; a courier who already had an offer for this job is never re-offered.</summary>
    public IReadOnlyList<DeliveryOffer> StartWave(IReadOnlyList<Guid> courierUserIds, DateTimeOffset now, TimeSpan ttl)
    {
        ArgumentNullException.ThrowIfNull(courierUserIds);
        if (Status != JobStatus.Offering)
        {
            return [];
        }

        Wave++;
        var created = new List<DeliveryOffer>();
        foreach (var courierUserId in courierUserIds.Distinct())
        {
            if (courierUserId == Guid.Empty || _offers.Any(offer => offer.CourierUserId == courierUserId))
            {
                continue;
            }

            var offer = DeliveryOffer.Create(Id, courierUserId, Wave, now, ttl);
            _offers.Add(offer);
            created.Add(offer);
        }

        return created;
    }

    public bool HasLiveOffers(DateTimeOffset now) => _offers.Any(offer => offer.IsLive(now));

    /// <summary>The in-memory half of an accept; the database race is settled by the store.</summary>
    public Result Accept(Guid offerId, Guid courierUserId, DateTimeOffset now)
    {
        if (Status != JobStatus.Offering)
        {
            return DispatchErrors.OfferUnavailable;
        }

        var offer = _offers.SingleOrDefault(row => row.Id == offerId);
        if (offer is null || offer.CourierUserId != courierUserId || !offer.IsLive(now))
        {
            return DispatchErrors.OfferUnavailable;
        }

        offer.Accept(now);
        Status = JobStatus.Assigned;
        Stage = DeliveryStage.ToRest;
        CourierUserId = courierUserId;
        AssignedAt = now;
        return Result.Success();
    }

    public Result Reject(Guid offerId, Guid courierUserId, DateTimeOffset now)
    {
        var offer = _offers.SingleOrDefault(row => row.Id == offerId && row.CourierUserId == courierUserId);
        if (offer is { Status: OfferStatus.Pending })
        {
            offer.Reject(now);
        }

        return Result.Success();
    }

    public IReadOnlyList<DeliveryOffer> ExpireOffers(DateTimeOffset now)
    {
        var expired = _offers.Where(offer => offer.Status == OfferStatus.Pending && now >= offer.ExpiresAt).ToArray();
        foreach (var offer in expired)
        {
            offer.Expire(now);
        }

        return expired;
    }

    /// <summary>Revokes every still-pending offer except the winner's; returns them for the notifications.</summary>
    public IReadOnlyList<DeliveryOffer> RevokePending(Guid exceptOfferId, DateTimeOffset now)
    {
        var revoked = _offers.Where(offer => offer.Status == OfferStatus.Pending && offer.Id != exceptOfferId).ToArray();
        foreach (var offer in revoked)
        {
            offer.Revoke(now);
        }

        return revoked;
    }

    public void Cancel(DateTimeOffset now)
    {
        if (Status is JobStatus.Canceled)
        {
            return;
        }

        Status = JobStatus.Canceled;
        CanceledAt = now;
        foreach (var offer in _offers.Where(offer => offer.Status == OfferStatus.Pending))
        {
            offer.Revoke(now);
        }
    }

    public void MirrorOrderStatus(string status)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        OrderStatus = status;
    }

    /// <summary>Raises the assignment event the outbox publishes; Accept itself stays event-free.</summary>
    public void AnnounceAssignment(Guid eventId, DateTimeOffset now, Guid? fleetId, string courierName, string courierPhone)
        => Raise(new CourierAssigned(eventId, now, OrderId, CourierUserId ?? throw new InvalidOperationException("No courier assigned."),
            fleetId, courierName, courierPhone));

    /// <summary>Records the stuck report once; true when this call raised it.</summary>
    public bool ReportStuck(Guid eventId, DateTimeOffset now)
    {
        if (StuckReportedAt is not null)
        {
            return false;
        }

        StuckReportedAt = now;
        Raise(new DeliveryStuck(eventId, now, OrderId, Wave));
        return true;
    }

    public Result Advance(DeliveryStage target, IReadOnlyCollection<Guid> checkedItems, IReadOnlyCollection<Guid> allLineIds,
        string orderStatus, DateTimeOffset now) => throw new NotImplementedException();

    public Result Withdraw(Guid courierUserId, string reason, DateTimeOffset now) => throw new NotImplementedException();

    public Result<DeliveryOutcome> Deliver(Guid courierUserId, long? cashCollected, DateTimeOffset now)
        => throw new NotImplementedException();
}
