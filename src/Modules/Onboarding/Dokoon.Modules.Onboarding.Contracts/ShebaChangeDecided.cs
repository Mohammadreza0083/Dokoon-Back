using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Contracts;

/// <summary>
/// An admin decided a partner's Sheba change. Identity writes the audit entry and Notifications tells a rejected
/// applicant. Accounts are masked; <paramref name="DecidedBy"/> is the admin's session user.
/// </summary>
public sealed record ShebaChangeDecided(Guid EventId, DateTimeOffset OccurredAt, Guid RequestId, Guid UserId, string Kind,
    bool Approved, Guid DecidedBy, string Reason, string? PreviousShebaMasked, string NewShebaMasked) : IDomainEvent;
