using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Catalog.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

/// <summary>Keeps the public restaurant average in step with delivered-order ratings.</summary>
public sealed class ApplyOrderRating(CatalogDbContext db) : IIntegrationEventConsumer<OrderRated>
{
    public async Task HandleAsync(OrderRated integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var restaurant = await db.Restaurants.SingleOrDefaultAsync(r => r.Id == integrationEvent.RestaurantId, ct);
        if (restaurant is null)
        {
            return;
        }

        restaurant.AddRating(integrationEvent.RestaurantStars);
        await db.SaveChangesAsync(ct);
    }
}
