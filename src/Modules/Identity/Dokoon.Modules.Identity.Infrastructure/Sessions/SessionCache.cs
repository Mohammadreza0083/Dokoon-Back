namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

/// <summary>What a request needs to know about a valid access token. Never contains a token.</summary>
public sealed record CachedSession(Guid SessionId, Guid UserId, string Audience, DateTimeOffset AccessExpiresAt,
    bool TracksIdleTime = false);

/// <summary>Redis in front of Postgres, keyed by the access-token hash. A miss or an outage falls back to the database.</summary>
public interface ISessionCache
{
    Task<CachedSession?> GetAsync(string accessTokenHash, CancellationToken ct);
    Task SetAsync(string accessTokenHash, CachedSession session, TimeSpan ttl, CancellationToken ct);
    Task RemoveAsync(IReadOnlyCollection<string> accessTokenHashes, CancellationToken ct);
}

/// <summary>The database side of validating an access token.</summary>
public interface ISessionLookup
{
    Task<CachedSession?> FindActiveByAccessHashAsync(string accessTokenHash, DateTimeOffset now, CancellationToken ct);
}
