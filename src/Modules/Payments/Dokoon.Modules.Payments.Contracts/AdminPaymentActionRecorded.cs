using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Contracts;

/// <summary>An admin payment action was committed; carries identifiers only, for the admin activity log.</summary>
public sealed record AdminPaymentActionRecorded(Guid EventId, DateTimeOffset OccurredAt, Guid ActorUserId, string Action,
    Guid PaymentId) : IDomainEvent;
