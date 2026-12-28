using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Application.Offers;
using Dokoon.Modules.Dispatch.Application.Presence;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Dispatch.Infrastructure;

public sealed class OfferWaves(INearbyCouriers nearby, ICourierPresenceStore presence, IDispatchWavePolicyStore policies,
    TimeProvider clock, ICourierEarningPolicy earnings)
{
    public static bool IsEligible(OrderDispatchInfo order)
        => order.Fulfillment == "delivery" && order.CourierMode == "loghmechi"
            && order.Status is "ACCEPTED" or "PREPARING" or "READY"
            && order.CityId is { } city && city != Guid.Empty;

    public async Task<IReadOnlyList<(Guid CourierUserId, OfferDto Offer)>> PlanAsync(
        DeliveryJob job, OrderDispatchInfo order, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(order);
        if (!IsEligible(order))
        {
            return [];
        }

        var now = clock.GetUtcNow();
        var policy = await policies.ReadAsync(ct);
        var ready = order.ReadyAt ?? (order.Status == "READY" ? now : (DateTimeOffset?)null);
        if (policy.Schedule(order.EstimatedReadyAt, ready) is not { } due)
        {
            return [];
        }

        job.ScheduleSearch(order.CityId!.Value, due);
        if (job.BeginWave(now, policy) is not { } wave)
        {
            return [];
        }

        var couriers = await nearby.FindAsync(order.RestaurantLocation, job.DispatchCityId!.Value, wave.RadiusKm, now, ct);
        var offers = job.OfferInCurrentWave(couriers, now);
        var result = new List<(Guid, OfferDto)>(offers.Count);
        foreach (var offer in offers)
        {
            var courier = await presence.GetAsync(offer.CourierUserId, ct);
            result.Add((offer.CourierUserId, offer.ToOffer(job, order, courier?.Location, await earnings.RateForAsync(offer.CourierUserId, ct))));
        }

        return result;
    }
}
