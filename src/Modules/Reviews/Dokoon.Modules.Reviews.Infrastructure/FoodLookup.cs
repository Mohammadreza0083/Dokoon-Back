using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Reviews.Application.Abstractions;

namespace Dokoon.Modules.Reviews.Infrastructure;

public sealed class FoodLookup(IRestaurantCatalog catalog) : IFoodLookup
{
    public async Task<Guid?> RestaurantForFoodAsync(Guid foodId, CancellationToken ct)
        => (await catalog.FoodForReviewAsync(foodId, ct))?.RestaurantId;
}
