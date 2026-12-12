using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace Dokoon.BuildingBlocks.Infrastructure.Realtime;

public sealed record RealtimeEvent(string Event, JsonElement Data);

/// <summary>Cross-instance fan-out of realtime frames: one Redis pub/sub channel per audience.</summary>
public interface IRealtimeBus
{
    ValueTask PublishAsync(string channel, RealtimeEvent message, CancellationToken ct);

    IAsyncEnumerable<RealtimeEvent> Subscribe(string channel, CancellationToken ct);
}

public static class RealtimeChannels
{
    public const string RestaurantPrefix = "rt:restaurant:";
    public const string OrderPrefix = "rt:order:";

    public static string Restaurant(Guid restaurantId) => RestaurantPrefix + restaurantId;
    public static string Order(Guid orderId) => OrderPrefix + orderId;
}

/// <summary>
/// Redis pub/sub: every instance receives every frame and forwards it to its local connections, so a
/// restaurant connected to one instance still sees an order changed on another.
/// </summary>
public sealed class RedisRealtimeBus(IConnectionMultiplexer redis) : IRealtimeBus
{
    public async ValueTask PublishAsync(string channel, RealtimeEvent message, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(channel);
        ArgumentNullException.ThrowIfNull(message);
        ct.ThrowIfCancellationRequested();
        var payload = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["event"] = message.Event,
            ["data"] = message.Data,
        });
        await redis.GetSubscriber().PublishAsync(RedisChannel.Literal(channel), payload);
    }

    public async IAsyncEnumerable<RealtimeEvent> Subscribe(string channel, [EnumeratorCancellation] CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(channel);
        var queue = Channel.CreateUnbounded<RealtimeEvent>(new UnboundedChannelOptions { SingleReader = true });
        var subscriber = redis.GetSubscriber();
        var redisChannel = RedisChannel.Literal(channel);
        Action<RedisChannel, RedisValue> handler = (_, value) =>
        {
            if (value.IsNullOrEmpty)
            {
                return;
            }

            using var document = JsonDocument.Parse(value.ToString());
            if (document.RootElement.TryGetProperty("event", out var name) && name.GetString() is { } eventName
                && document.RootElement.TryGetProperty("data", out var data))
            {
                queue.Writer.TryWrite(new RealtimeEvent(eventName, data.Clone()));
            }
        };
        await subscriber.SubscribeAsync(redisChannel, handler);
        try
        {
            await foreach (var message in queue.Reader.ReadAllAsync(ct))
            {
                yield return message;
            }
        }
        finally
        {
            await subscriber.UnsubscribeAsync(redisChannel, handler);
            queue.Writer.TryComplete();
        }
    }
}

public static class RealtimeRegistration
{
    /// <summary>Adds the shared bus. The Redis connection opens on first use, so start-up never depends on it.</summary>
    public static IServiceCollection AddDokoonRealtime(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IConnectionMultiplexer>(provider =>
        {
            var configuration = provider.GetRequiredService<IConfiguration>();
            var options = ConfigurationOptions.Parse(
                configuration["Redis:ConnectionString"] ?? throw new InvalidOperationException("Redis:ConnectionString is required."));
            options.AbortOnConnectFail = false;
            return ConnectionMultiplexer.Connect(options);
        });
        services.TryAddSingleton<IRealtimeBus, RedisRealtimeBus>();
        return services;
    }
}
