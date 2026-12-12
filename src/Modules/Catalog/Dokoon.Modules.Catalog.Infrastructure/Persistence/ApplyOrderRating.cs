using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.Modules.Catalog.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

/// <summary>Keeps the public restaurant average in step with delivered-order ratings, once per event.</summary>
public sealed class ApplyOrderRating(CatalogDbContext db, InboxGuard<CatalogDbContext> inbox)
    : IIntegrationEventConsumer<OrderRated>
{
    public async Task HandleAsync(OrderRated integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await inbox.TryMarkProcessedAsync(integrationEvent.EventId, nameof(ApplyOrderRating), ct))
        {
            return;
        }

        var restaurant = await db.Restaurants.SingleOrDefaultAsync(r => r.Id == integrationEvent.RestaurantId, ct);
        if (restaurant is not null)
        {
            restaurant.AddRating(integrationEvent.RestaurantStars);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
