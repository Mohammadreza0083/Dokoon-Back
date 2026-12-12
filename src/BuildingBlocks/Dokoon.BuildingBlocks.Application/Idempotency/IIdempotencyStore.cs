namespace Dokoon.BuildingBlocks.Application.Idempotency;

public abstract record IdempotencyBegin
{
    private IdempotencyBegin()
    {
    }

    /// <summary>The caller owns the key and must complete or release it.</summary>
    public sealed record Started : IdempotencyBegin;

    /// <summary>A stored response; Location is a created resource's URL, replayed with it.</summary>
    public sealed record Replay(int StatusCode, string Body, string? Location = null) : IdempotencyBegin;

    public sealed record InProgress : IdempotencyBegin;

    /// <summary>The key was already used for a different request.</summary>
    public sealed record Mismatch : IdempotencyBegin;
}

public interface IIdempotencyStore
{
    Task<IdempotencyBegin> BeginAsync(string scope, string key, string requestHash, CancellationToken ct);

    /// <summary>Stores the response for replay. <paramref name="location"/> keeps a created resource's URL.</summary>
    Task CompleteAsync(string scope, string key, int statusCode, string responseBody, CancellationToken ct,
        string? location = null);

    Task ReleaseAsync(string scope, string key, CancellationToken ct);
}
