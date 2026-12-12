// TDD skeleton (E7)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Domain.Jobs;


public enum JobStatus { Offering, Assigned, Delivered, Canceled }

public enum DeliveryStage { ToRest, Pickup, ToCust, Handover }

public sealed record DeliveryOutcome(long Earn, bool CashMismatch);

public sealed class DeliveryJob : AggregateRoot<Guid>
{
    private DeliveryJob() { }

    public Guid OrderId { get; private set; }
    public JobStatus Status { get; private set; }
    public DeliveryStage? Stage { get; private set; }
    public Guid? CourierUserId { get; private set; }
    public Guid? FleetId { get; private set; }
    public int Wave { get; private set; }
    public string OrderStatus { get; private set; } = null!;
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

    public static DeliveryJob Open(Guid orderId, bool cashOrder, long dueToman, long earnToman, DateTimeOffset now)
        => throw new NotImplementedException();

    public IReadOnlyList<DeliveryOffer> StartWave(IReadOnlyList<Guid> courierUserIds, DateTimeOffset now, TimeSpan ttl)
        => throw new NotImplementedException();

    public Result Accept(Guid offerId, Guid courierUserId, DateTimeOffset now) => throw new NotImplementedException();

    public Result Reject(Guid offerId, Guid courierUserId, DateTimeOffset now) => throw new NotImplementedException();

    public void ExpireOffers(DateTimeOffset now) => throw new NotImplementedException();

    public void Cancel(DateTimeOffset now) => throw new NotImplementedException();

    public void MirrorOrderStatus(string status) => throw new NotImplementedException();

    public Result Advance(DeliveryStage target, IReadOnlyCollection<Guid> checkedItems, IReadOnlyCollection<Guid> allLineIds,
        string orderStatus, DateTimeOffset now) => throw new NotImplementedException();

    public Result Withdraw(Guid courierUserId, string reason, DateTimeOffset now) => throw new NotImplementedException();

    public Result<DeliveryOutcome> Deliver(Guid courierUserId, long? cashCollected, DateTimeOffset now)
        => throw new NotImplementedException();
}
