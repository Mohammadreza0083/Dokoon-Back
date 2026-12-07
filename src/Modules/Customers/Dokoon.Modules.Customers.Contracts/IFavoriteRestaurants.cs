// TDD skeleton (E4): contract only; FavoriteEndpointTests define the behavior.
namespace Dokoon.Modules.Customers.Contracts;

/// <summary>B-21: lets Catalog mark cards with isFavorite without reading the customers schema.</summary>
public interface IFavoriteRestaurants
{
    /// <returns>The subset of <paramref name="restaurantIds"/> that <paramref name="userId"/> has saved.</returns>
    Task<IReadOnlySet<Guid>> FavoriteIdsAsync(Guid userId, IReadOnlyCollection<Guid> restaurantIds, CancellationToken ct);
}
