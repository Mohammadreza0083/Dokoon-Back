using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Catalog.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class BannerTargetCatalog(CatalogDbContext db) : IBannerTargetCatalog
{
    public async Task<BannerTargets> ListAsync(Guid? cityId, CancellationToken ct)
    {
        var restaurants = db.Restaurants.AsNoTracking().Apply(new VisibleRestaurants());
        if (cityId is { } city)
        {
            restaurants = restaurants.Where(restaurant => restaurant.CityId == city);
        }

        var options = await restaurants.OrderBy(restaurant => restaurant.Name).ThenBy(restaurant => restaurant.Id)
            .Select(restaurant => new { restaurant.Id, restaurant.Name }).ToArrayAsync(ct);
        var categories = await db.Cuisines.AsNoTracking().Where(category => category.IsActive)
            .OrderBy(category => category.Sort).ThenBy(category => category.Id)
            .Select(category => new { category.Id, category.Title }).ToArrayAsync(ct);
        return new BannerTargets(options.Select(restaurant => new BannerTargetOption(restaurant.Id.ToString(), restaurant.Name)).ToArray(),
            categories.Select(category => new BannerTargetOption(category.Id.ToString(), category.Title)).ToArray());
    }

    public Task<string?> NameAsync(Guid cityId, string kind, Guid id, CancellationToken ct)
        => kind switch
        {
            "rest" => db.Restaurants.AsNoTracking().Apply(new VisibleRestaurants())
                .Where(restaurant => restaurant.CityId == cityId && restaurant.Id == id)
                .Select(restaurant => (string?)restaurant.Name).SingleOrDefaultAsync(ct),
            "cat" => db.Cuisines.AsNoTracking().Where(category => category.IsActive && category.Id == id)
                .Select(category => (string?)category.Title).SingleOrDefaultAsync(ct),
            _ => Task.FromResult<string?>(null),
        };
}
