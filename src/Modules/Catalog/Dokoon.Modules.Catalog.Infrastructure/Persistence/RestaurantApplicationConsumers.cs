using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Catalog.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

/// <summary>
/// E5 B-28: a submitted registration makes (or updates) the manager's Pending restaurant so the
/// panel can prepare the menu right away. Idempotent: a redelivered event updates instead of adding.
/// </summary>
public sealed class RestaurantApplicationSubmittedConsumer(CatalogDbContext db, TimeProvider clock)
    : IIntegrationEventConsumer<RestaurantApplicationSubmitted>
{
    public async Task HandleAsync(RestaurantApplicationSubmitted integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var location = GeoPoint.Create(integrationEvent.Lat, integrationEvent.Lng);
        if (location.IsFailure)
        {
            return;
        }

        var courier = integrationEvent.DeliveryProvider switch
        {
            "RESTAURANT" => "own",
            "LOGHMECHI" => "loghmechi",
            _ => null,
        };

        var existing = await db.Restaurants
            .SingleOrDefaultAsync(row => row.ManagerUserId == integrationEvent.UserId && row.DeletedAt == null, ct);
        if (existing is null)
        {
            var created = Restaurant.Create(
                integrationEvent.UserId,
                new RestaurantDetails(integrationEvent.Name, null, integrationEvent.AddressText, location.Value, null),
                integrationEvent.CityId,
                deliveryFee: 0,
                clock.GetUtcNow());
            if (created.IsFailure)
            {
                return;
            }

            // Registration's cash choice wins over the Create default.
            created.Value.UpdateSettings(integrationEvent.AllowCash, allowExtras: true, etaMin: 30, etaMax: 45,
                defaultCourier: courier, ownCourierFee: integrationEvent.OwnCourierFee, ownCourierRadiusKm: integrationEvent.OwnCourierRadiusKm);
            db.Restaurants.Add(created.Value);
        }
        else
        {
            existing.UpdateProfile(integrationEvent.Name, integrationEvent.AddressText, location.Value, integrationEvent.CityId);

            // A resubmission carries a fresh registration: its settings apply to the existing row too.
            existing.UpdateSettings(integrationEvent.AllowCash, allowExtras: true, etaMin: 30, etaMax: 45,
                defaultCourier: courier, ownCourierFee: integrationEvent.OwnCourierFee, ownCourierRadiusKm: integrationEvent.OwnCourierRadiusKm);
        }

        await db.SaveChangesAsync(ct);
    }
}

/// <summary>E5 B-28: an approved registration activates the restaurant. A rejection changes nothing.</summary>
public sealed class RestaurantApplicationApprovedConsumer(CatalogDbContext db)
    : IIntegrationEventConsumer<RestaurantApplicationApproved>
{
    public async Task HandleAsync(RestaurantApplicationApproved integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var restaurant = await db.Restaurants
            .SingleOrDefaultAsync(row => row.ManagerUserId == integrationEvent.UserId && row.DeletedAt == null, ct);
        if (restaurant is null)
        {
            return;
        }

        restaurant.Activate();
        await db.SaveChangesAsync(ct);
    }
}
