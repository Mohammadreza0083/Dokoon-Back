using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Catalog.Domain.Restaurants;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class OwnCourierAvailabilityPublisher(IRealtimeBus realtime) : IIntegrationEventConsumer<OwnCourierAvailabilityChanged>
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public Task HandleAsync(OwnCourierAvailabilityChanged message, CancellationToken ct)
        => realtime.PublishAsync(RealtimeChannels.Restaurant(message.RestaurantId), new RealtimeEvent("settings.updated",
            JsonSerializer.SerializeToElement(new
            {
                ownCourierAvailableToday = message.Available,
                ownCourierUnavailableUntil = message.UnavailableUntil,
                fallbackToLoghmechi = message.FallbackToLoghmechi,
            }, WebJson)), ct).AsTask();
}
