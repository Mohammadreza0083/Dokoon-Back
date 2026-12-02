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
    Task<User?> GetByPhoneAsync(PhoneNumber phone, CancellationToken ct);
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct);
}

public interface ISessionRepository
{
    void Add(Session session);

    /// <summary>Locks the row (FOR UPDATE) so two refreshes with the same token are serialized.</summary>
    Task<Session?> GetByRefreshHashForUpdateAsync(string refreshTokenHash, CancellationToken ct);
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
}
