// TDD skeleton (E4): contract only; FavoriteEndpointTests define the behavior.
namespace Dokoon.Modules.Catalog.Contracts;

/// <summary>What other modules may ask the catalog (B-21 favorites).</summary>
public interface IRestaurantCatalog
{
    /// <summary>Active and not deleted: what customers may see.</summary>
    Task<bool> IsVisibleAsync(Guid restaurantId, CancellationToken ct);
}
