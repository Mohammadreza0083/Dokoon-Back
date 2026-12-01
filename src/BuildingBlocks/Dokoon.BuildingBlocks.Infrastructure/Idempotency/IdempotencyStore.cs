using Microsoft.EntityFrameworkCore;

namespace Dokoon.BuildingBlocks.Infrastructure.Idempotency;

public abstract record IdempotencyBegin
{
    private IdempotencyBegin()
    {
    }

    /// <summary>The caller owns the key and must call CompleteAsync.</summary>
    public sealed record Started : IdempotencyBegin;

    public sealed record Replay(int StatusCode, string Body) : IdempotencyBegin;

    public sealed record InProgress : IdempotencyBegin;

    /// <summary>The key was already used for a different request.</summary>
    public sealed record Mismatch : IdempotencyBegin;
}

public sealed class IdempotencyStore(PlatformDbContext db, TimeProvider clock)
{
    public const int MaxKeyLength = 128;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    public async Task<IdempotencyBegin> BeginAsync(string scope, string key, string requestHash, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.IdempotencyKeys.Where(x => x.Scope == scope && x.Key == key && x.ExpiresAt <= now).ExecuteDeleteAsync(ct);

        // The primary key makes this the atomic claim: of two concurrent callers, one inserts.
        var inserted = await db.Database.ExecuteSqlAsync(
            $"INSERT INTO platform.idempotency_keys (scope, key, request_hash, expires_at) VALUES ({scope}, {key}, {requestHash}, {now + Lifetime}) ON CONFLICT DO NOTHING",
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

        return existing is { StatusCode: { } status, ResponseBody: { } body }
            ? new IdempotencyBegin.Replay(status, body)
            : new IdempotencyBegin.InProgress();
    }

    public async Task CompleteAsync(string scope, string key, int statusCode, string responseBody, CancellationToken ct)
        => await db.IdempotencyKeys
            .Where(x => x.Scope == scope && x.Key == key)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.StatusCode, statusCode).SetProperty(x => x.ResponseBody, responseBody), ct);
}
