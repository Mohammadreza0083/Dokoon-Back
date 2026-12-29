using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Catalog.Application.Panel;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class ManagedRestaurants(CatalogDbContext db) : IManagedRestaurants, IManagedRestaurantDirectory
{
    public Task<bool> ExistsAsync(Guid managerId, CancellationToken ct)
        => db.Restaurants.AsNoTracking().Apply(new OwnedRestaurant(managerId)).AnyAsync(ct);

    public Task<Restaurant?> FindAsync(Guid managerId, CancellationToken ct)
        => db.Restaurants.Apply(new OwnedRestaurant(managerId)).SingleOrDefaultAsync(ct);

    public Task<bool> HasActiveForManagerAsync(Guid managerUserId, CancellationToken ct)
        => db.Restaurants.AsNoTracking().Apply(new ActiveRestaurant(managerUserId)).AnyAsync(ct);

    public Task<RestaurantManager?> FindManagerAsync(Guid restaurantId, CancellationToken ct)
        => db.Restaurants.AsNoTracking().Where(restaurant => restaurant.Id == restaurantId)
            .Select(restaurant => new RestaurantManager(restaurant.ManagerUserId, restaurant.Name)).SingleOrDefaultAsync(ct);

    private sealed class OwnedRestaurant : Specification<Restaurant>
    {
        public OwnedRestaurant(Guid managerId) => Where(r => r.ManagerUserId == managerId && r.DeletedAt == null);
    }

    private sealed class ActiveRestaurant : Specification<Restaurant>
    {
        public ActiveRestaurant(Guid managerId)
            => Where(r => r.ManagerUserId == managerId && r.Status == RestaurantStatus.Active && r.DeletedAt == null);
    }
}
