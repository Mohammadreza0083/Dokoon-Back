using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Contracts;

public sealed record OrderPickupRefundRequested(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId,
    Guid PaymentId, long AmountToman) : IDomainEvent;
