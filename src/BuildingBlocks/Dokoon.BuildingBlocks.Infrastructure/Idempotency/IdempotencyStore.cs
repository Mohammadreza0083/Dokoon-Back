using Dokoon.BuildingBlocks.Application.Idempotency;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.BuildingBlocks.Infrastructure.Idempotency;

public sealed class IdempotencyStore(PlatformDbContext db, TimeProvider clock) : IIdempotencyStore
{
    public const int MaxKeyLength = 128;
    public const int MaxLocationLength = 1024;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    /// <summary>
    /// How long a claim stays owned without a completed response. A caller that dies mid-request
    /// leaves the row behind; after this lease another attempt takes it over instead of waiting a day.
    /// </summary>
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(60);

    public async Task<IdempotencyBegin> BeginAsync(string scope, string key, string requestHash, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.IdempotencyKeys.Where(x => x.Scope == scope && x.Key == key && x.ExpiresAt <= now).ExecuteDeleteAsync(ct);

        // The primary key makes this the atomic claim: of two concurrent callers, one inserts.
        var lockedUntil = now + Lease;
        var inserted = await db.Database.ExecuteSqlAsync(
            $"INSERT INTO platform.idempotency_keys (scope, key, request_hash, expires_at, locked_until) VALUES ({scope}, {key}, {requestHash}, {now + Lifetime}, {lockedUntil}) ON CONFLICT DO NOTHING",
            ct);
        if (inserted == 1)
        {
            return new IdempotencyBegin.Started();
        }

        var existing = await db.IdempotencyKeys.AsNoTracking().SingleOrDefaultAsync(x => x.Scope == scope && x.Key == key, ct);
        if (existing is null)
        {
            return new IdempotencyBegin.InProgress();
        }

        if (!string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
        {
            return new IdempotencyBegin.Mismatch();
        }

        if (existing is { StatusCode: { } status, ResponseBody: { } body })
        {
            return new IdempotencyBegin.Replay(status, body, existing.Location);
        }

        // The previous owner may have died after claiming: take over only once its lease lapsed.
        var takenOver = await db.IdempotencyKeys
            .Where(x => x.Scope == scope && x.Key == key && x.StatusCode == null && x.LockedUntil <= now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LockedUntil, lockedUntil), ct);
        return takenOver == 1 ? new IdempotencyBegin.Started() : new IdempotencyBegin.InProgress();
    }

    public async Task CompleteAsync(string scope, string key, int statusCode, string responseBody, CancellationToken ct,
        string? location = null)
        => await db.IdempotencyKeys
            .Where(x => x.Scope == scope && x.Key == key)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.StatusCode, statusCode)
                .SetProperty(x => x.ResponseBody, responseBody)
                .SetProperty(x => x.Location, location), ct);

    /// <summary>Frees an unfinished claim; a completed response stays for replay.</summary>
    public Task ReleaseAsync(string scope, string key, CancellationToken ct)
        => db.IdempotencyKeys
            .Where(x => x.Scope == scope && x.Key == key && x.StatusCode == null)
            .ExecuteDeleteAsync(ct);
}
