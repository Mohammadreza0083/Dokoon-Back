using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Application.Offers;
using Dokoon.Modules.Dispatch.Application.Presence;
using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Dispatch.Infrastructure;

/// <summary>Builds the next wave of a job and its notification payloads, without saving.</summary>
public sealed class OfferWaves(
    INearbyCouriers nearby, ICourierPresenceStore presence, DispatchOptions options, TimeProvider clock)
{
    public async Task<IReadOnlyList<(Guid CourierUserId, OfferDto Offer)>> PlanAsync(
        DeliveryJob job, OrderDispatchInfo order, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(order);
        var now = clock.GetUtcNow();
        var radius = OfferEconomics.RadiusForWave(job.Wave + 1, options);
        var couriers = await nearby.FindAsync(order.RestaurantLocation, radius, options.WaveSize, job.Id, now, ct);
        var offers = job.StartWave(couriers, now, TimeSpan.FromSeconds(options.OfferTtlSeconds));
        var planned = new List<(Guid, OfferDto)>(offers.Count);
        foreach (var offer in offers)
        {
            var courier = await presence.GetAsync(offer.CourierUserId, ct);
            planned.Add((offer.CourierUserId, offer.ToOffer(job, order, courier?.Location)));
        }

        return planned;
    }
}
