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
    public long? DeliveryFeeToman { get; private set; }
    public decimal? CommissionRate { get; private set; }
    public long? CommissionToman { get; private set; }
    public long? CashCollectedToman { get; private set; }
    public bool CashMismatch { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }
    public DateTimeOffset? AssignedAt { get; private set; }
    public DateTimeOffset? DeliveredAt { get; private set; }
    public DateTimeOffset? CanceledAt { get; private set; }
    public DateTimeOffset? StuckReportedAt { get; private set; }
    public Guid? DispatchCityId { get; private set; }
    public DateTimeOffset? SearchDueAt { get; private set; }
    public DateTimeOffset? SearchStartedAt { get; private set; }
    public DateTimeOffset? WaveEndsAt { get; private set; }
    public DateTimeOffset? FirstCycleExhaustedAt { get; private set; }
    public string? CustomerChoice { get; private set; }
    public Guid? CustomerChoiceId { get; private set; }
    public DateTimeOffset? CustomerChoiceAt { get; private set; }

    /// <summary>EF materializes the persisted offers here so wave and accept rules see them.</summary>
    public ICollection<DeliveryOffer> Offers => _offers;

    public static DeliveryJob Open(Guid orderId, bool cashOrder, long dueToman, long earnToman, DateTimeOffset now, long? deliveryFeeToman = null)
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
            DeliveryFeeToman = deliveryFeeToman,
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

    public void ScheduleSearch(Guid cityId, DateTimeOffset dueAt)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(cityId, Guid.Empty);
        DispatchCityId ??= cityId;
        if (Status == JobStatus.Offering && SearchStartedAt is null)
        {
            SearchDueAt = dueAt;
        }
    }

    public ActiveCourierWave? BeginWave(DateTimeOffset now, DispatchWavePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (Status != JobStatus.Offering || SearchDueAt is not { } due || now < due)
        {
            return null;
        }

        if (Wave > 0 && SearchStartedAt is null)
        {
            SearchStartedAt = OpenedAt;
            WaveEndsAt = _offers.Select(offer => (DateTimeOffset?)offer.ExpiresAt).Max();
        }

        if (WaveEndsAt is { } end && now < end)
        {
            return null;
        }

        bool repeating = Wave >= policy.Waves.Count;
        // Without a finished window (a courier just withdrew) this round is the last chance before "not found".
        if (repeating && WaveEndsAt is { } finished)
        {
            FirstCycleExhaustedAt ??= finished;
        }

        var next = repeating ? new DispatchWaveRule(null, policy.RepeatSeconds) : policy.Waves[Wave];
        Wave++;
        SearchStartedAt ??= now;
        var expiresAt = now.AddSeconds(next.Seconds);
        WaveEndsAt = expiresAt;
        return new ActiveCourierWave(next.RadiusKm, expiresAt);
    }

    public IReadOnlyList<DeliveryOffer> OfferInCurrentWave(IReadOnlyList<Guid> courierUserIds, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(courierUserIds);
        if (Status != JobStatus.Offering || WaveEndsAt is not { } end || end <= now)
        {
            return [];
        }

        var offeredThisWave = _offers.Where(offer => offer.Wave == Wave).Select(offer => offer.CourierUserId).ToHashSet();
        var created = new List<DeliveryOffer>();
        foreach (var courier in courierUserIds)
        {
            if (courier != Guid.Empty && offeredThisWave.Add(courier))
            {
                var offer = DeliveryOffer.Create(Id, courier, Wave, now, end - now);
                _offers.Add(offer);
                created.Add(offer);
            }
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

    public bool AssignManually(Guid courierUserId, DateTimeOffset now)
    {
        if (Status != JobStatus.Offering && (Status != JobStatus.Assigned || Stage is not (DeliveryStage.ToRest or DeliveryStage.Pickup)))
        {
            return false;
        }

        Status = JobStatus.Assigned;
        Stage = DeliveryStage.ToRest;
        CourierUserId = courierUserId;
        AssignedAt = now;
        return true;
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

    public Result<NoCourierChoiceDecision> SelectNoCourierChoice(string choice, DateTimeOffset now)
    {
        if (CustomerChoice == choice && CustomerChoiceId is { } priorId && CustomerChoiceAt is { } priorAt
            && (choice != "WAIT" || Status == JobStatus.Offering))
        {
            return new NoCourierChoiceDecision(priorId, OrderId, choice, priorAt);
        }

        if (FirstCycleExhaustedAt is null || choice is not ("WAIT" or "PICKUP" or "CANCEL"))
        {
            return new Error("INVALID_TRANSITION", "The order has no failed courier search.", ErrorKind.Conflict);
        }

        if (Status == JobStatus.Assigned && Stage is DeliveryStage.ToRest or DeliveryStage.Pickup)
        {
            return new Error("COURIER_FOUND", "A courier already accepted this delivery.", ErrorKind.Conflict);
        }

        if (Status != JobStatus.Offering)
        {
            return new Error("INVALID_TRANSITION", "The delivery cannot change its courier search.", ErrorKind.Conflict);
        }

        var id = Ids.New();
        CustomerChoice = choice;
        CustomerChoiceId = id;
        CustomerChoiceAt = now;
        if (choice != "WAIT")
        {
            Cancel(now);
            Raise(new NoCourierChoiceClaimed(id, now, OrderId, choice));
        }

        return new NoCourierChoiceDecision(id, OrderId, choice, now);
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
    {
        if (Status != JobStatus.Assigned)
        {
            throw new InvalidOperationException("No active courier assignment.");
        }

        FleetId = fleetId;
        Raise(new CourierAssigned(eventId, now, OrderId, CourierUserId ?? throw new InvalidOperationException("No courier assigned."),
            fleetId, courierName, courierPhone));
    }

    public long OfferEarning(decimal rate)
        => DeliveryFeeToman is { } fee ? fee - FinanceCommission.Amount(fee, rate) : EarnToman;

    public void SnapshotCommission(decimal rate)
    {
        if (DeliveryFeeToman is not { } fee || Status != JobStatus.Assigned) return;
        CommissionRate = rate;
        CommissionToman = FinanceCommission.Amount(fee, rate);
        EarnToman = fee - CommissionToman.Value;
    }

    public void RestoreFleet(Guid? fleetId)
    {
        if (Status == JobStatus.Assigned)
        {
            FleetId ??= fleetId;
        }
    }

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

    public DeliveryIssue ReportIssue(string kind, string? reason, DateTimeOffset now)
    {
        var courierUserId = CourierUserId!.Value;
        Raise(new DeliveryIssueReported(Ids.New(), now, OrderId, courierUserId, kind, reason));
        return new DeliveryIssue(Id, courierUserId, kind, reason, now);
    }

    public Result Advance(DeliveryStage target, IReadOnlyCollection<Guid> checkedItems, IReadOnlyCollection<Guid> allLineIds,
        string orderStatus, DateTimeOffset now)
    {
        if (Status != JobStatus.Assigned || Stage is null)
        {
            return DispatchErrors.StageInvalid;
        }

        if (Stage == target)
        {
            return Result.Success();
        }

        var next = Stage.Value switch
        {
            DeliveryStage.ToRest => DeliveryStage.Pickup,
            DeliveryStage.Pickup => DeliveryStage.ToCust,
            DeliveryStage.ToCust => DeliveryStage.Handover,
            _ => (DeliveryStage?)null,
        };
        if (next != target)
        {
            return DispatchErrors.StageInvalid;
        }

        if (target == DeliveryStage.ToCust)
        {
            if (orderStatus is not ("READY" or "ON_THE_WAY"))
            {
                return DispatchErrors.OrderNotReady;
            }

            var checkedSet = checkedItems.ToHashSet();
            var lineSet = allLineIds.ToHashSet();
            if (!lineSet.IsSubsetOf(checkedSet) || !checkedSet.IsSubsetOf(lineSet))
            {
                return DispatchErrors.ChecklistIncomplete;
            }
        }

        Stage = target;
        var courierUserId = CourierUserId!.Value;
        Raise(new DeliveryStageChanged(Ids.New(), now, OrderId, courierUserId, StageText(target)));
        if (target == DeliveryStage.ToCust)
        {
            Raise(new DeliveryPickedUp(Ids.New(), now, OrderId, courierUserId));
        }

        return Result.Success();
    }

    public Result Withdraw(Guid courierUserId, string reason, DateTimeOffset now)
    {
        if (Status != JobStatus.Assigned || CourierUserId != courierUserId)
        {
            return DispatchErrors.StageInvalid;
        }

        if (Stage is DeliveryStage.ToCust or DeliveryStage.Handover)
        {
            return DispatchErrors.WithdrawNotAllowed;
        }

        _offers.SingleOrDefault(offer => offer.CourierUserId == courierUserId && offer.Status == OfferStatus.Accepted && offer.WithdrawnAt == null)
            ?.Withdraw(now);
        Status = JobStatus.Offering;
        Stage = null;
        CourierUserId = null;
        // The next sweep searches again at once. "Not found" and the customer's choice belong to the earlier
        // search: they may only come back after one more round finds nobody.
        WaveEndsAt = null;
        FirstCycleExhaustedAt = null;
        StuckReportedAt = null;
        CustomerChoice = null;
        CustomerChoiceId = null;
        CustomerChoiceAt = null;

        Raise(new CourierReleased(Ids.New(), now, OrderId, courierUserId, "withdraw"));
        return Result.Success();
    }

    public Result<DeliveryOutcome> Deliver(Guid courierUserId, long? cashCollected, DateTimeOffset now)
    {
        if (Status == JobStatus.Delivered)
        {
            return CourierUserId == courierUserId
                ? new DeliveryOutcome(EarnToman, CashMismatch)
                : DispatchErrors.StageInvalid;
        }

        if (Status != JobStatus.Assigned || CourierUserId != courierUserId || Stage != DeliveryStage.Handover)
        {
            return DispatchErrors.StageInvalid;
        }

        if (CashOrder && cashCollected is null)
        {
            return DispatchErrors.CashRequired;
        }

        CashCollectedToman = CashOrder ? cashCollected : null;
        CashMismatch = CashOrder && cashCollected != DueToman;
        Status = JobStatus.Delivered;
        DeliveredAt = now;
        Raise(new DeliveryCompleted(Ids.New(), now, OrderId, courierUserId, FleetId, CashOrder, DueToman,
            CashCollectedToman, CashMismatch, EarnToman));
        return new DeliveryOutcome(EarnToman, CashMismatch);
    }

    private static string StageText(DeliveryStage stage) => stage switch
    {
        DeliveryStage.ToRest => "toRest",
        DeliveryStage.Pickup => "pickup",
        DeliveryStage.ToCust => "toCust",
        DeliveryStage.Handover => "handover",
        _ => throw new ArgumentOutOfRangeException(nameof(stage)),
    };
}
