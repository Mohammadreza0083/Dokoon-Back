using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Contracts;

/// <summary>
/// A fleet driver was deactivated: Identity revokes only the courier-audience sessions of that user,
/// never the customer session of the same person (unlike SubjectSuspended, which bans the whole user).
/// </summary>
public sealed record CourierAccessRevoked(Guid EventId, DateTimeOffset OccurredAt, Guid UserId) : IDomainEvent;
