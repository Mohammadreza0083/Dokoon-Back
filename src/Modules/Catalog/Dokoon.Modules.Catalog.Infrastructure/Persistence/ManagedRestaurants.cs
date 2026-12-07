using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Catalog.Application.Panel;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class ManagedRestaurants(CatalogDbContext db) : IManagedRestaurants
{
    public Task<bool> ExistsAsync(Guid managerId, CancellationToken ct)
        => db.Restaurants.AsNoTracking().Apply(new OwnedRestaurant(managerId)).AnyAsync(ct);

    public Task<Restaurant?> FindAsync(Guid managerId, CancellationToken ct)
        => db.Restaurants.Apply(new OwnedRestaurant(managerId)).SingleOrDefaultAsync(ct);

    private sealed class OwnedRestaurant : Specification<Restaurant>
    {
        public OwnedRestaurant(Guid managerId) => Where(r => r.ManagerUserId == managerId && r.DeletedAt == null);
    }
}
