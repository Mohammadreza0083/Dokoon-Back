using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Catalog.Application.Discovery;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class CatalogCardsProvider(CatalogDbContext db, CatalogPresentation presentation, IDeliveryFeePolicy delivery,
    IGlobalFinancePolicy finance, IOptions<CatalogOptions> options, TimeProvider clock)
    : IRestaurantCatalog, IRestaurantCards
{
    public Task<Guid[]> RestaurantsInCityAsync(Guid cityId, CancellationToken ct)
        => db.Restaurants.Where(r => r.CityId == cityId).Select(r => r.Id).ToArrayAsync(ct);

    public Task<FoodReviewTarget?> FoodForReviewAsync(Guid foodId, CancellationToken ct)
        => db.Foods.AsNoTracking().Where(food => food.Id == foodId && food.DeletedAt == null)
            .Join(db.Restaurants.AsNoTracking().Apply(new VisibleRestaurants()), food => food.RestaurantId, restaurant => restaurant.Id,
                (food, restaurant) => new FoodReviewTarget(food.Id, restaurant.Id))
            .SingleOrDefaultAsync(ct);

    public Task<bool> IsVisibleAsync(Guid restaurantId, CancellationToken ct)
        => db.Restaurants.AsNoTracking().Apply(new VisibleRestaurant(restaurantId)).AnyAsync(ct);

    public async Task<RestaurantCheckoutSnapshot?> GetForCheckoutAsync(Guid restaurantId, CancellationToken ct)
    {
        var restaurant = await db.Restaurants.AsNoTracking().Apply(new VisibleRestaurant(restaurantId)).SingleOrDefaultAsync(ct);
        if (restaurant is null)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var platform = await finance.ReadAsync(ct);
        var effectiveCourier = restaurant.EffectiveCourierAt(now);
        var fee = effectiveCourier == "own" && restaurant.OwnCourierFee is { } ownFee ? ownFee : delivery.FeeFor(restaurant);
        var radius = effectiveCourier == "own" && restaurant.OwnCourierRadiusKm is { } ownRadius
            ? ownRadius : options.Value.MaxDeliveryKm;
        return new RestaurantCheckoutSnapshot(
            restaurant.Id, restaurant.CityId, restaurant.Location, restaurant.IsOpenAt(now),
            restaurant.AllowCash, restaurant.AllowExtras, fee, restaurant.MinOrder, restaurant.EtaMin,
            restaurant.EtaMax, restaurant.CommissionRateFor(platform.DefaultCommissionRate), restaurant.DefaultCourier, restaurant.DebtCapOverride,
            effectiveCourier is not null, effectiveCourier, radius, platform.CourierFeeTiers, platform.CourierCommissionRate, delivery.FeeFor(restaurant));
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
        var highlights = await presentation.HighlightsAsync(rows.Select(r => r.Restaurant), ct);
        var tiers = await presentation.CourierFeeTiersAsync(ct);
        var now = clock.GetUtcNow();
        return rows.ToDictionary(r => r.Restaurant.Id, r => presentation.Card(r.Restaurant, r.DistanceKm, now, saved, highlights, tiers));
    }

    /// <summary>Same radius rule as the customer list: the straight-line distance to the restaurant is within the limit.</summary>
    public Task<bool> DeliversToAsync(Guid restaurantId, GeoPoint point, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(point);
        var maxKm = options.Value.MaxDeliveryKm;
        return db.Restaurants.AsNoTracking().Apply(new VisibleRestaurant(restaurantId))
            .AnyAsync(r => CatalogSql.DistanceKm(r.Lat, r.Lng, point.Lat, point.Lng) <= maxKm, ct);
    }

    public Task<Guid?> RestaurantOfManagerAsync(Guid managerUserId, CancellationToken ct)
        => db.Restaurants.AsNoTracking()
            .Where(r => r.ManagerUserId == managerUserId && r.DeletedAt == null)
            .Select(r => (Guid?)r.Id)
            .SingleOrDefaultAsync(ct);

    public async Task<RestaurantOrderInfo?> OrderInfoAsync(Guid restaurantId, CancellationToken ct)
    {
        var row = await db.Restaurants.AsNoTracking()
            .Where(r => r.Id == restaurantId && r.DeletedAt == null)
            .Select(r => new { r.Name, r.Phone, r.Lat, r.Lng, r.AddressText })
            .SingleOrDefaultAsync(ct);
        return row is null
            ? null
            : new RestaurantOrderInfo(row.Name, row.Phone ?? string.Empty, GeoPoint.Create(row.Lat, row.Lng).Value, row.AddressText);
    }
}
