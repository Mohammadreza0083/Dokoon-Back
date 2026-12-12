// TDD skeleton (E7)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Contracts;


public sealed record CourierAssigned(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid CourierUserId,
    Guid? FleetId, string CourierName, string CourierPhone) : IDomainEvent;

public sealed record CourierReleased(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid CourierUserId,
    string Reason) : IDomainEvent;

public sealed record DeliveryStageChanged(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid CourierUserId,
    string Stage) : IDomainEvent;

public sealed record DeliveryPickedUp(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid CourierUserId) : IDomainEvent;

public sealed record DeliveryCompleted(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid CourierUserId, Guid? FleetId,
    bool CashOrder, long DueToman, long? CashCollectedToman, bool CashMismatch, long EarnToman) : IDomainEvent;

public sealed record DeliveryIssueReported(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid CourierUserId,
    string Kind, string? Reason) : IDomainEvent;

public sealed record DeliveryStuck(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, int Waves) : IDomainEvent;
