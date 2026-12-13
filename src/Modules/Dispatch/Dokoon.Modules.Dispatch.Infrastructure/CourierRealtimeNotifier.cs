using System.Text.Json;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Application.Offers;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Dokoon.Modules.Dispatch.Infrastructure;


/// <summary>Publishes courier frames on the courier's own channel; a Redis outage never fails a command.</summary>
public sealed partial class CourierRealtimeNotifier(IRealtimeBus bus, ILogger<CourierRealtimeNotifier> logger) : ICourierNotifier
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public Task OfferCreatedAsync(Guid courierUserId, OfferDto offer, CancellationToken ct)
        => PublishAsync(courierUserId, "offer.created", offer, ct);

    public Task OfferRevokedAsync(Guid courierUserId, Guid offerId, string reason, CancellationToken ct)
        => PublishAsync(courierUserId, "offer.revoked", new { offerId, reason }, ct);

    public Task ActiveOrderChangedAsync(Guid courierUserId, string @event, object data, CancellationToken ct)
        => PublishAsync(courierUserId, @event, data, ct);

    private async Task PublishAsync(Guid courierUserId, string @event, object data, CancellationToken ct)
    {
        try
        {
            await bus.PublishAsync(RealtimeChannels.Courier(courierUserId),
                new RealtimeEvent(@event, JsonSerializer.SerializeToElement(data, Web)), ct);
        }
        catch (RedisException error)
        {
            LogUndelivered(@event, error.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Courier frame {Event} was not delivered ({ErrorType})")]
    private partial void LogUndelivered(string @event, string errorType);
}
