using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace Dokoon.BuildingBlocks.Infrastructure.Realtime;

public sealed record RealtimeEvent(string Event, JsonElement Data);

/// <summary>An open subscription, already attached to the channel when created.</summary>
public interface IRealtimeSubscription : IAsyncDisposable
{
    IAsyncEnumerable<RealtimeEvent> Events { get; }
}

/// <summary>Cross-instance fan-out of realtime frames: one Redis pub/sub channel per audience.</summary>
public interface IRealtimeBus
{
    ValueTask PublishAsync(string channel, RealtimeEvent message, CancellationToken ct);

    /// <summary>Subscribes before returning, so no frame published after the call can be missed.</summary>
    Task<IRealtimeSubscription> SubscribeAsync(string channel, CancellationToken ct);
}

public static class RealtimeChannels
{
    public const string RestaurantPrefix = "rt:restaurant:";
    public const string OrderPrefix = "rt:order:";
    public const string CourierPrefix = "rt:courier:";

    public static string Restaurant(Guid restaurantId) => RestaurantPrefix + restaurantId;
    public static string Order(Guid orderId) => OrderPrefix + orderId;
    public static string Courier(Guid userId) => CourierPrefix + userId;
}

/// <summary>
/// Redis pub/sub: every instance receives every frame and forwards it to its local connections, so a
/// restaurant connected to one instance still sees an order changed on another.
/// </summary>
public sealed class RedisRealtimeBus(IConnectionMultiplexer redis) : IRealtimeBus
{
    /// <summary>A slow subscriber loses its oldest frames instead of growing without bound.</summary>
    public const int SubscriberBuffer = 256;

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

    public async Task<IRealtimeSubscription> SubscribeAsync(string channel, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(channel);
        ct.ThrowIfCancellationRequested();
        var queue = Channel.CreateBounded<RealtimeEvent>(new BoundedChannelOptions(SubscriberBuffer)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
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
        return new Subscription(queue.Reader.ReadAllAsync(ct), async () =>
        {
            await subscriber.UnsubscribeAsync(redisChannel, handler);
            queue.Writer.TryComplete();
        });
    }

    private sealed class Subscription(IAsyncEnumerable<RealtimeEvent> events, Func<ValueTask> unsubscribe)
        : IRealtimeSubscription
    {
        public IAsyncEnumerable<RealtimeEvent> Events => events;

        public ValueTask DisposeAsync() => unsubscribe();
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
