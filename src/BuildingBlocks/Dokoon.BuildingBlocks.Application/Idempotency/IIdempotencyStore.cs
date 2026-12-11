namespace Dokoon.BuildingBlocks.Application.Idempotency;

public abstract record IdempotencyBegin
{
    private IdempotencyBegin()
    {
    }

    /// <summary>The caller owns the key and must complete or release it.</summary>
    public sealed record Started : IdempotencyBegin;

    public sealed record Replay(int StatusCode, string Body) : IdempotencyBegin;

    public sealed record InProgress : IdempotencyBegin;

    /// <summary>The key was already used for a different request.</summary>
    public sealed record Mismatch : IdempotencyBegin;
}

public interface IIdempotencyStore
{
    Task<IdempotencyBegin> BeginAsync(string scope, string key, string requestHash, CancellationToken ct);

    Task CompleteAsync(string scope, string key, int statusCode, string responseBody, CancellationToken ct);

    Task ReleaseAsync(string scope, string key, CancellationToken ct);
}
