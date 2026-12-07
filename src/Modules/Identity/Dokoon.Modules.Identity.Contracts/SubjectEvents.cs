using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Contracts;

/// <summary>Why a subject (a user) lost access. Stable strings: they are stored and audited.</summary>
public static class SuspensionReasons
{
    /// <summary>The customer deleted the account (B-19). Final: the phone number is freed for a new user.</summary>
    public const string AccountDeleted = "account-deleted";

    /// <summary>An admin banned the user (B-51, B-53). Reversible with <see cref="SubjectReinstated"/>.</summary>
    public const string Banned = "banned";

    public static readonly IReadOnlyList<string> All = [AccountDeleted, Banned];
}

/// <summary>
/// Published by any module (Customers, Onboarding, Admin) through its outbox. Identity consumes it once
/// (inbox), marks the user suspended or deleted, and revokes every session of the user at once.
/// </summary>
public sealed record SubjectSuspended(Guid EventId, DateTimeOffset OccurredAt, Guid UserId, string Reason) : IDomainEvent;

/// <summary>Lifts a ban. Has no effect on a deleted account.</summary>
public sealed record SubjectReinstated(Guid EventId, DateTimeOffset OccurredAt, Guid UserId) : IDomainEvent;

/// <summary>Log out removes push registrations tied to any generation of a customer session.</summary>
public sealed record CustomerSessionsLoggedOut(Guid EventId, DateTimeOffset OccurredAt, Guid UserId, Guid[] SessionIds) : IDomainEvent;
