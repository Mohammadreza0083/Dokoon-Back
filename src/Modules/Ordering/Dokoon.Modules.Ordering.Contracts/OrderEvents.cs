// TDD skeleton (E6)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Contracts;

public sealed record OrderPlaced(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid RestaurantId, Guid CustomerUserId) : IDomainEvent;
public sealed record OrderStatusChanged(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid RestaurantId, Guid CustomerUserId, string Status, int EtaMin, int EtaMax)
    : IDomainEvent
{
    public bool AcceptanceStarted { get; init; }
}

public sealed record OrderCanceled(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid RestaurantId, Guid CustomerUserId, string By, string ReasonId) : IDomainEvent;
public sealed record OrderExpired(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid RestaurantId, Guid CustomerUserId) : IDomainEvent;

public sealed record OrderCourierRequested(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid RestaurantId, Guid CustomerUserId) : IDomainEvent;
