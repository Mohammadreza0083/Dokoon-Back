using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.Modules.Reviews.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class ApplyFoodRating(CatalogDbContext db, InboxGuard<CatalogDbContext> inbox)
    : IIntegrationEventConsumer<FoodRatingChanged>
{
    public async Task HandleAsync(FoodRatingChanged integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await inbox.TryMarkProcessedAsync(integrationEvent.EventId, nameof(ApplyFoodRating), ct))
        {
            return;
        }

        // Separate dispatchers can deliver snapshots out of order. Compare and update atomically.
        await db.Foods.Where(food => food.Id == integrationEvent.FoodId
                && food.FoodRatingRevision < integrationEvent.Revision)
            .ExecuteUpdateAsync(update => update
                .SetProperty(food => food.Rating, integrationEvent.Average)
                .SetProperty(food => food.ReviewCount, integrationEvent.Count)
                .SetProperty(food => food.FoodRatingRevision, integrationEvent.Revision), ct);
        await transaction.CommitAsync(ct);
    }
}
