// TDD skeleton (E9)
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Reviews.Contracts;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class ApplyFoodRating : IIntegrationEventConsumer<FoodRatingChanged>
{
    public Task HandleAsync(FoodRatingChanged integrationEvent, CancellationToken ct) => throw new NotImplementedException();
}
