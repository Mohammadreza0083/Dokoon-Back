using System.Text.Json;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

public sealed class UserRepository(IdentityDbContext db) : IUserRepository
{
    public void Add(User user) => db.Users.Add(user);

    public Task<User?> GetByPhoneAsync(PhoneNumber phone, CancellationToken ct)
        => db.Users.FirstOrDefaultAsync(u => u.Phone == phone.Value && u.Status != UserStatus.Deleted, ct);

    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct)
        => db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public async Task RetirePhoneChallengesAsync(string canonicalPhone, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"otp:" + canonicalPhone}, 0))", ct);
        await db.OtpChallenges.Where(challenge => challenge.Phone == canonicalPhone)
            .ExecuteUpdateAsync(update => update.SetProperty(c => c.ExpiresAt, c => c.CreatedAt), ct);
    }
}

public sealed class SessionRepository(IdentityDbContext db) : ISessionRepository
{
    public void Add(Session session) => db.Sessions.Add(session);

    public async Task<Session?> GetByRefreshHashForUpdateAsync(string refreshTokenHash, CancellationToken ct, bool lockAdmin = false)
    {
        if (lockAdmin)
        {
            var audience = Audience.Admin.ToClaim();
            // Disabling an account takes the admin row before writing sessions. Refresh uses the same order.
            await db.Database.ExecuteSqlAsync($"""
                SELECT admin.id FROM identity.admin_users admin
                JOIN identity.users users ON users.phone = admin.phone
                JOIN identity.sessions sessions ON sessions.user_id = users.id
                WHERE sessions.refresh_token_hash = {refreshTokenHash} AND sessions.audience = {audience}
                FOR UPDATE OF admin
                """, ct);
        }

        // FOR UPDATE cannot be wrapped in a subquery, so the raw SQL is materialized as it is. The hash is unique.
        var rows = await db.Sessions
            .FromSql($"SELECT * FROM identity.sessions WHERE refresh_token_hash = {refreshTokenHash} FOR UPDATE")
            .ToListAsync(ct);
        return rows.SingleOrDefault();
    }
}

public sealed class SessionLookup(IDbContextFactory<IdentityDbContext> contexts) : ISessionLookup
{
    public async Task<CachedSession?> FindActiveByAccessHashAsync(string accessTokenHash, DateTimeOffset now, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var row = await db.Sessions.AsNoTracking()
            .Where(s => s.AccessTokenHash == accessTokenHash && s.RevokedAt == null && s.RotatedAt == null && s.AccessExpiresAt > now)
            .Select(s => new { s.Id, s.UserId, s.Audience, s.AccessExpiresAt, s.DeviceId, s.FamilyStartedAt })
            .FirstOrDefaultAsync(ct);
        if (row is null)
        {
            return null;
        }

        var browser = SessionPolicy.IsAdminBrowser(row.Audience, row.DeviceId);
        if (browser)
        {
            // The rolling idle deadline and refresh rotation share one row. A late or concurrent request
            // cannot renew an expired, rotated or revoked generation.
            var next = now + SessionPolicy.AdminBrowserIdleLifetime;
            var familyEnd = row.FamilyStartedAt + SessionPolicy.MaxFamilyLifetime(row.Audience);
            var idleEnd = next < familyEnd ? next : familyEnd;
            var touched = await db.Sessions.Where(session => session.Id == row.Id && session.RevokedAt == null &&
                    session.RotatedAt == null && session.AccessExpiresAt > now && session.RefreshExpiresAt > now)
                .ExecuteUpdateAsync(update => update.SetProperty(session => session.RefreshExpiresAt,
                    session => session.RefreshExpiresAt < idleEnd ? idleEnd : session.RefreshExpiresAt), ct);
            if (touched == 0)
            {
                return null;
            }
        }

        return new CachedSession(row.Id, row.UserId, row.Audience.ToClaim(), row.AccessExpiresAt, browser);
    }
}

public sealed partial class SessionRevoker(
    IDbContextFactory<IdentityDbContext> contexts, ISessionCache cache, ILogger<SessionRevoker>? logger = null) : ISessionRevoker
{
    /// <summary>Logout ends the whole login: every generation of the family, not only the row the caller holds.</summary>
    public async Task RevokeSessionAsync(Guid sessionId, string reason, DateTimeOffset now, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var at = now.ToUniversalTime();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var sessions = await db.Database.SqlQuery<LoggedOutSession>($"""
            UPDATE identity.sessions SET revoked_at = {at}, revoke_reason = {reason}
            WHERE family_id = (SELECT family_id FROM identity.sessions WHERE id = {sessionId}) AND revoked_at IS NULL
            RETURNING id AS session_id, access_token_hash AS access_hash, user_id, audience AS audience_name
            """).ToListAsync(ct);

        if (reason == "logout" && sessions.Count > 0 && string.Equals(sessions[0].AudienceName, nameof(Audience.Customer), StringComparison.OrdinalIgnoreCase))
        {
            var loggedOut = new CustomerSessionsLoggedOut(Ids.New(), at, sessions[0].UserId, sessions.Select(session => session.SessionId).ToArray());
            db.Set<OutboxMessage>().Add(new OutboxMessage
            {
                Id = loggedOut.EventId,
                OccurredAt = at,
                Type = OutboxMessage.TypeNameOf(typeof(CustomerSessionsLoggedOut)),
                Payload = JsonSerializer.Serialize(loggedOut),
            });
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
        await EvictAsync(sessions.Select(session => session.AccessHash).ToList(), ct);
    }

    public async Task RevokeFamilyExceptAsync(Guid familyId, Guid exceptSessionId, string reason, DateTimeOffset now, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var at = now.ToUniversalTime();
        var hashes = await db.Database.SqlQuery<string>($"""
            UPDATE identity.sessions SET revoked_at = {at}, revoke_reason = {reason}
            WHERE family_id = {familyId} AND id <> {exceptSessionId} AND revoked_at IS NULL
            RETURNING access_token_hash AS "Value"
            """).ToListAsync(ct);

        await EvictAsync(hashes, ct);
    }

    /// <summary>Ban or deletion: every family of the user, on this factory's own connection.</summary>
    public async Task<int> RevokeAllForUserAsync(Guid userId, string reason, DateTimeOffset now, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var hashes = await db.Database.SqlQuery<string>($"""
            UPDATE identity.sessions SET revoked_at = {now.ToUniversalTime()}, revoke_reason = {reason}
            WHERE user_id = {userId} AND revoked_at IS NULL
            RETURNING access_token_hash AS "Value"
            """).ToListAsync(ct);

        await EvictAsync(hashes, ct);
        return hashes.Count;
    }

    public async Task<int> RevokeAllForUserExceptAsync(Guid userId, Guid exceptSessionId, string reason, DateTimeOffset now, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var hashes = await db.Database.SqlQuery<string>($"""
            UPDATE identity.sessions SET revoked_at = {now.ToUniversalTime()}, revoke_reason = {reason}
            WHERE user_id = {userId} AND id <> {exceptSessionId} AND revoked_at IS NULL
            RETURNING access_token_hash AS "Value"
            """).ToListAsync(ct);

        await EvictAsync(hashes, ct);
        return hashes.Count;
    }

    public async Task<int> RevokeAllForUserAudienceAsync(Guid userId, Audience audience, string reason, DateTimeOffset now, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var audienceClaim = audience.ToClaim();
        var hashes = await db.Database.SqlQuery<string>($"""
            UPDATE identity.sessions SET revoked_at = {now.ToUniversalTime()}, revoke_reason = {reason}
            WHERE user_id = {userId} AND audience = {audienceClaim} AND revoked_at IS NULL
            RETURNING access_token_hash AS "Value"
            """).ToListAsync(ct);

        await EvictAsync(hashes, ct);
        return hashes.Count;
    }

    private sealed record LoggedOutSession(Guid SessionId, string AccessHash, Guid UserId, string AudienceName);

    // The revocation is already committed; a cache outage must not turn a logout into an error. The
    // entry can then live for at most its short TTL.
    private async Task EvictAsync(List<string> hashes, CancellationToken ct)
    {
        if (hashes.Count == 0)
        {
            return;
        }

        try
        {
            await cache.RemoveAsync(hashes, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (logger is not null)
            {
                LogEvictionFailed(logger, ex.GetType().Name, hashes.Count);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Session cache eviction failed ({ExceptionType}) for {Count} entries; they expire on their own")]
    private static partial void LogEvictionFailed(ILogger logger, string exceptionType, int count);
}
