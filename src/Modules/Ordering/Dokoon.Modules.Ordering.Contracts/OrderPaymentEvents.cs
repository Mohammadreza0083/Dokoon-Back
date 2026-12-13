// TDD skeleton (E8)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Contracts;

public sealed record OrderPaymentOrphaned(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid PaymentId, long AmountToman) : IDomainEvent;
public sealed record OrderAwaitingPayment(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, Guid CustomerUserId) : IDomainEvent;
