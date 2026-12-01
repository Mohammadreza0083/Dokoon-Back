using System.Text.Json;
using StackExchange.Redis;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

/// <summary>Connects on first use, so start-up never depends on Redis.</summary>
public sealed class SessionRedis(string connectionString) : IAsyncDisposable
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMilliseconds(500);

    private readonly Lazy<Task<ConnectionMultiplexer>> _connection = new(() =>
    {
        var options = ConfigurationOptions.Parse(connectionString);
        options.AbortOnConnectFail = false;

        // Short timeouts: when Redis is down a request falls back to Postgres quickly instead of hanging.
        options.AsyncTimeout = (int)CommandTimeout.TotalMilliseconds;
        options.SyncTimeout = (int)CommandTimeout.TotalMilliseconds;
        return ConnectionMultiplexer.ConnectAsync(options);
    });

    public async Task<IDatabase> GetDatabaseAsync() => (await _connection.Value).GetDatabase();

    public async ValueTask DisposeAsync()
    {
        if (_connection.IsValueCreated)
        {
            await (await _connection.Value).DisposeAsync();
        }
    }
}

public sealed class RedisSessionCache(SessionRedis redis) : ISessionCache
{
    private const string KeyPrefix = "identity:session:";

    public async Task<CachedSession?> GetAsync(string accessTokenHash, CancellationToken ct)
    {
        var database = await redis.GetDatabaseAsync();
        var value = await database.StringGetAsync(KeyPrefix + accessTokenHash).WaitAsync(ct);
        return value.IsNullOrEmpty ? null : JsonSerializer.Deserialize<CachedSession>((string)value!);
    }

    public async Task SetAsync(string accessTokenHash, CachedSession session, TimeSpan ttl, CancellationToken ct)
    {
        var database = await redis.GetDatabaseAsync();
        await database.StringSetAsync(KeyPrefix + accessTokenHash, JsonSerializer.Serialize(session), ttl).WaitAsync(ct);
    }

    public async Task RemoveAsync(IReadOnlyCollection<string> accessTokenHashes, CancellationToken ct)
    {
        var database = await redis.GetDatabaseAsync();
        await database.KeyDeleteAsync(accessTokenHashes.Select(h => (RedisKey)(KeyPrefix + h)).ToArray()).WaitAsync(ct);
    }
}
