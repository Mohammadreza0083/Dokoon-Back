using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Application.Abstractions;

/// <summary>Opaque tokens: random 32-byte values; only a keyed hash of a token is ever stored.</summary>
public interface ITokenService
{
    string NewToken();

    /// <summary>HMAC-SHA256 under the server-side key. Deterministic, so it can be indexed and looked up.</summary>
    string Hash(string token);
}

public interface IUserRepository
{
    void Add(User user);
    /// <summary>The live user of the number. Deleted users are skipped: their number belongs to the next sign-up.</summary>
    Task<User?> GetByPhoneAsync(PhoneNumber phone, CancellationToken ct);
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct);
    Task RetirePhoneChallengesAsync(string canonicalPhone, CancellationToken ct);
}

public interface ISessionRepository
{
    void Add(Session session);

    /// <summary>Locks the row (FOR UPDATE) so two refreshes with the same token are serialized.</summary>
    Task<Session?> GetByRefreshHashForUpdateAsync(string refreshTokenHash, CancellationToken ct, bool lockAdmin = false);
}

/// <summary>
/// Revokes and commits at once on its own connection, then evicts the cache. A revocation must survive
/// the rollback of the command that asked for it (a refresh that detects reuse fails, yet must still
/// revoke the family) and must be visible to the very next request.
/// </summary>
public interface ISessionRevoker
{
    Task RevokeSessionAsync(Guid sessionId, string reason, DateTimeOffset now, CancellationToken ct);

    /// <summary>Revokes every live session of the family except <paramref name="exceptSessionId"/>, which the caller holds locked.</summary>
    Task RevokeFamilyExceptAsync(Guid familyId, Guid exceptSessionId, string reason, DateTimeOffset now, CancellationToken ct);

    /// <summary>
    /// Revokes every live session of every family of the user (ban, account deletion) on its own
    /// connection, so a rollback of the caller cannot bring them back, and evicts every cache entry.
    /// Returns how many sessions were revoked.
    /// </summary>
    Task<int> RevokeAllForUserAsync(Guid userId, string reason, DateTimeOffset now, CancellationToken ct);

    /// <summary>As <see cref="RevokeAllForUserAsync"/>, but keeps <paramref name="exceptSessionId"/> (admin password change, E3 T4).</summary>
    Task<int> RevokeAllForUserExceptAsync(Guid userId, Guid exceptSessionId, string reason, DateTimeOffset now, CancellationToken ct);

    /// <summary>
    /// Revokes every live session of one audience only: deactivating a fleet driver ends his courier
    /// sessions while the customer session of the same person stays.
    /// </summary>
    Task<int> RevokeAllForUserAudienceAsync(Guid userId, Dokoon.Modules.Identity.Domain.Sessions.Audience audience, string reason, DateTimeOffset now, CancellationToken ct);
}

/// <summary>
/// Remembers which integration events this module already applied. Works inside the command's
/// transaction, so a rolled-back command leaves the event unprocessed and it is retried.
/// </summary>
public interface IMessageInbox
{
    /// <returns>True the first time; false when <paramref name="consumer"/> already handled <paramref name="messageId"/>.</returns>
    Task<bool> TryMarkProcessedAsync(Guid messageId, string consumer, CancellationToken ct);
}
