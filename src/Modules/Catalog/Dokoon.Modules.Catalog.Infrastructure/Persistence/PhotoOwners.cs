using Dokoon.Modules.Catalog.Application.Photos;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class PhotoOwners(CatalogDbContext db) : IPhotoOwners
{
    public Task<PhotoOwner?> FindAsync(Guid foodId, CancellationToken ct)
        => db.Foods.AsNoTracking().Where(f => f.Id == foodId && f.DeletedAt == null)
            .Join(db.Restaurants.Where(r => r.DeletedAt == null), f => f.RestaurantId, r => r.Id,
                (_, r) => new PhotoOwner(r.Id, r.ManagerUserId)).SingleOrDefaultAsync(ct);
}
