namespace Dokoon.Modules.Reviews.Application.Abstractions;

public interface IFoodLookup
{
    Task<Guid?> RestaurantForFoodAsync(Guid foodId, CancellationToken ct);
}
