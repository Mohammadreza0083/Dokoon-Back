using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Application.Offers;

public static class OfferMapping
{
    /// <summary>The courier-facing offer: areas only, never a customer name, phone or address.</summary>
    public static OfferDto ToOffer(this DeliveryOffer offer, DeliveryJob job, OrderDispatchInfo order, GeoPoint? courierLocation, decimal commissionRate = 0)
    {
        var km = order.RestaurantLocation.DistanceKmTo(order.CustomerLocation);
        var kmToRest = courierLocation is null ? 0 : courierLocation.DistanceKmTo(order.RestaurantLocation);
        return new OfferDto(
            offer.Id,
            order.RestaurantName,
            order.RestaurantArea,
            order.CustomerArea,
            Math.Round(km, 1),
            Math.Round(kmToRest, 1),
            OfferEconomics.Minutes(kmToRest, km),
            job.OfferEarning(commissionRate),
            job.CashOrder,
            offer.ExpiresAt, offer.Wave);
    }
}
