// TDD skeleton (E8)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Contracts;

public sealed record PaymentSucceeded(Guid EventId, DateTimeOffset OccurredAt, Guid PaymentId, Guid OrderId, long AmountToman, string Provider) : IDomainEvent;
public sealed record PaymentFailed(Guid EventId, DateTimeOffset OccurredAt, Guid PaymentId, Guid OrderId, string Reason) : IDomainEvent;
public sealed record PaymentRefunded(Guid EventId, DateTimeOffset OccurredAt, Guid PaymentId, Guid OrderId, long AmountToman) : IDomainEvent;
public sealed record RestaurantDebtPaid(Guid EventId, DateTimeOffset OccurredAt, Guid PaymentId, Guid RestaurantId, long AmountToman, string Provider) : IDomainEvent;
