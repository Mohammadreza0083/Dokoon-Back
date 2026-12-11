using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Catalog.Application.Discovery;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class CatalogCardsProvider(CatalogDbContext db, CatalogPresentation presentation, IDeliveryFeePolicy delivery, TimeProvider clock)
    : IRestaurantCatalog, IRestaurantCards
{
    public Task<bool> IsVisibleAsync(Guid restaurantId, CancellationToken ct)
        => db.Restaurants.AsNoTracking().Apply(new VisibleRestaurant(restaurantId)).AnyAsync(ct);

    public async Task<RestaurantCheckoutSnapshot?> GetForCheckoutAsync(Guid restaurantId, CancellationToken ct)
    {
        var restaurant = await db.Restaurants.AsNoTracking().Apply(new VisibleRestaurant(restaurantId)).SingleOrDefaultAsync(ct);
        return restaurant is null ? null : new RestaurantCheckoutSnapshot(
            restaurant.Id, restaurant.CityId, restaurant.Location, restaurant.IsOpenAt(clock.GetUtcNow()),
            restaurant.AllowCash, restaurant.AllowExtras, delivery.FeeFor(restaurant), restaurant.MinOrder, restaurant.EtaMin,
            restaurant.EtaMax, restaurant.CommissionPercent);
    }

    public async Task<IReadOnlyList<FoodCheckoutSnapshot>> FoodsForCheckoutAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var rows = await db.Foods.AsNoTracking().Where(f => f.DeletedAt == null && ids.Contains(f.Id))
            .Join(db.Restaurants.AsNoTracking().Apply(new VisibleRestaurants()), f => f.RestaurantId, r => r.Id,
                (food, restaurant) => new { Food = food, restaurant.AllowExtras }).ToArrayAsync(ct);
        var now = clock.GetUtcNow();
        return rows.Select(row => new FoodCheckoutSnapshot(row.Food.Id, row.Food.RestaurantId, row.Food.Name, row.Food.Price,
            row.Food.CustomerPriceAt(now), row.Food.Available, row.Food.Groups.Where(g => row.AllowExtras || !g.IsExtra).Select(g =>
                new CheckoutOptionGroup(g.Id, g.Title, g.Min, g.Max, g.Options.Select(o =>
                    new CheckoutOption(o.Id, o.Name, o.Price, o.Available)).ToArray())).ToArray())).ToArray();
    }

    public async Task<IReadOnlyDictionary<Guid, RestaurantCardDto>> CardsAsync(IReadOnlyCollection<Guid> ids, GeoPoint? point, Guid? customerId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var source = db.Restaurants.AsNoTracking().Apply(new VisibleRestaurants()).Where(r => ids.Contains(r.Id));
        var rows = await (point is null
            ? source.Select(r => new RestaurantRow { Restaurant = r })
            : source.Select(r => new RestaurantRow { Restaurant = r, DistanceKm = CatalogSql.DistanceKm(r.Lat, r.Lng, point.Lat, point.Lng) }))
            .ToArrayAsync(ct);
        var saved = await presentation.FavoriteIdsAsync(customerId, rows.Select(r => r.Restaurant.Id), ct);
        var now = clock.GetUtcNow();
        return rows.ToDictionary(r => r.Restaurant.Id, r => presentation.Card(r.Restaurant, r.DistanceKm, now, saved));
    }

    public Task<bool> DeliversToAsync(Guid restaurantId, GeoPoint point, CancellationToken ct)
        => throw new NotImplementedException();

    public Task<Guid?> RestaurantOfManagerAsync(Guid managerUserId, CancellationToken ct)
        => throw new NotImplementedException();

    public Task<RestaurantOrderInfo?> OrderInfoAsync(Guid restaurantId, CancellationToken ct)
        => throw new NotImplementedException();
}
