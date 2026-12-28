using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Sessions;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

/// <summary>Redis first, Postgres as the source of truth. Revocation commits to Postgres and evicts the entry at once.</summary>
public sealed partial class OpaqueSessionValidator(
    ITokenService tokens, ISessionCache cache, ISessionLookup lookup, TimeProvider clock, ILogger<OpaqueSessionValidator> logger)
    : IAccessTokenValidator
{
    /// <summary>Bounds how long a rotated access token can still be answered from the cache.</summary>
    private static readonly TimeSpan MaxCacheLifetime = TimeSpan.FromSeconds(60);

    public async Task<AccessPrincipal?> ValidateAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var hash = tokens.Hash(token);
        var now = clock.GetUtcNow();
        var adminAudience = Audience.Admin.ToClaim();

        var cached = await TryCacheAsync(() => cache.GetAsync(hash, ct));
        if (cached is not null && cached.AccessExpiresAt > now && cached.Audience != adminAudience)
        {
            return ToPrincipal(cached);
        }

        var session = await lookup.FindActiveByAccessHashAsync(hash, now, ct);
        if (session is null)
        {
            return null;
        }

        var remaining = session.AccessExpiresAt - now;
        var ttl = remaining < MaxCacheLifetime ? remaining : MaxCacheLifetime;
        // Admin revocations commit with the account update; all admin sessions consult that committed state.
        if (!session.TracksIdleTime && session.Audience != adminAudience && ttl > TimeSpan.Zero)
        {
            await TryCacheAsync(async () =>
            {
                await cache.SetAsync(hash, session, ttl, ct);
                return (CachedSession?)null;
            });
        }

        return ToPrincipal(session);
    }

    private static AccessPrincipal ToPrincipal(CachedSession session) => new(session.UserId, session.Audience, session.SessionId);

    // Redis is an optimization: an outage must not turn into failed requests.
    private async Task<CachedSession?> TryCacheAsync(Func<Task<CachedSession?>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogCacheUnavailable(logger, ex.GetType().Name);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Session cache unavailable ({ExceptionType}); using the database")]
    private static partial void LogCacheUnavailable(ILogger logger, string exceptionType);
}
