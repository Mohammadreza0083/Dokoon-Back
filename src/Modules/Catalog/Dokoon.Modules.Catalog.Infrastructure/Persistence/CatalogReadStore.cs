using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Catalog.Application.Discovery;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Finance.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class CatalogReadStore(CatalogDbContext db, IOptions<CatalogOptions> options) : ICatalogReads
{
    public async Task<IReadOnlyList<RestaurantRow>> RestaurantsAsync(RestaurantCriteria criteria, string sort, ScorePosition? after,
        int count, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var source = db.Restaurants.AsNoTracking().Apply(new VisibleRestaurants(criteria, now));
        if (criteria.HasDiscount == true)
        {
            source = source.Where(r => db.Foods.Any(f => f.RestaurantId == r.Id && f.DeletedAt == null
                && f.Discount != null && (f.Discount.EndsAt == null || f.Discount.EndsAt > now)));
        }

        if (criteria.Text is { } text)
        {
            source = source.Where(r => r.SearchText.Contains(text) || EF.Functions.TrigramsAreSimilar(r.SearchText, text)
                || db.Foods.Any(f => f.RestaurantId == r.Id && f.DeletedAt == null
                    && (f.SearchText.Contains(text) || EF.Functions.TrigramsAreSimilar(f.SearchText, text))));
        }

        var point = criteria.Point;
        if (point is not null)
        {
            var maxKm = options.Value.MaxDeliveryKm;
            source = source.Where(r => CatalogSql.DistanceKm(r.Lat, r.Lng, point.Lat, point.Lng) <= maxKm);
        }

        var scored = point is null
            ? source.Select(r => new { Restaurant = r, DistanceKm = (double?)null })
            : source.Select(r => new { Restaurant = r, DistanceKm = (double?)CatalogSql.DistanceKm(r.Lat, r.Lng, point.Lat, point.Lng) });
        var rows = sort switch
        {
            "eta" => scored.Select(c => new RestaurantRow { Restaurant = c.Restaurant, DistanceKm = c.DistanceKm, Score = c.Restaurant.EtaMin }),
            "fee" => ScoreByFee(scored.Select(c => new RestaurantRow { Restaurant = c.Restaurant, DistanceKm = c.DistanceKm, Score = c.Restaurant.DeliveryFee }),
                point is null ? null : criteria.CourierFeeTiers, now),
            "distance" => scored.Select(c => new RestaurantRow { Restaurant = c.Restaurant, DistanceKm = c.DistanceKm, Score = c.DistanceKm ?? 0 }),
            _ => scored.Select(c => new RestaurantRow { Restaurant = c.Restaurant, DistanceKm = c.DistanceKm, Score = c.Restaurant.Rating }),
        };
        return await rows.Apply(new RestaurantPage(sort, after, count)).ToArrayAsync(ct);
    }

    /// <summary>Sorts by the fee that the card shows: the distance tier for a Dokoon courier, otherwise the restaurant fee.</summary>
    private static IQueryable<RestaurantRow> ScoreByFee(IQueryable<RestaurantRow> rows, IReadOnlyList<CourierFeeTier>? tiers, DateTimeOffset now)
    {
        if (tiers is not { Count: > 0 })
        {
            return rows;
        }

        // Start from the open tier and add the step back to every nearer tier that still covers the distance.
        double open = tiers[^1].Fee;
        var priced = rows.Select(row => new FeeRow
        {
            Row = row,
            Tiered = row.Restaurant.DefaultCourier == "loghmechi"
                || (row.Restaurant.OwnCourierUnavailableUntil > now && row.Restaurant.FallbackToLoghmechi),
            Fee = open,
        });
        for (var index = 0; index < tiers.Count - 1; index++)
        {
            double step = tiers[index].Fee - tiers[index + 1].Fee;
            var reach = tiers[index].UpToKm;
            priced = priced.Select(item => new FeeRow
            {
                Row = item.Row,
                Tiered = item.Tiered,
                Fee = item.Fee + (item.Row.DistanceKm <= reach ? step : 0),
            });
        }

        return priced.Select(item => new RestaurantRow
        {
            Restaurant = item.Row.Restaurant,
            DistanceKm = item.Row.DistanceKm,
            Score = item.Tiered ? item.Fee : item.Row.Score,
        });
    }

    private sealed class FeeRow
    {
        public required RestaurantRow Row { get; init; }
        public required bool Tiered { get; init; }
        public required double Fee { get; init; }
    }

    public Task<RestaurantDetailsRow?> RestaurantAsync(Guid id, CancellationToken ct)
        => db.Restaurants.AsNoTracking().Apply(new VisibleRestaurant(id))
            .Select(r => new RestaurantDetailsRow(r, db.Foods.Any(f => f.RestaurantId == r.Id && f.DeletedAt == null)))
            .SingleOrDefaultAsync(ct);

    public async Task<MenuRows?> MenuAsync(Guid id, CancellationToken ct)
    {
        var restaurant = await db.Restaurants.AsNoTracking().Apply(new VisibleRestaurant(id)).SingleOrDefaultAsync(ct);
        if (restaurant is null)
        {
            return null;
        }

        var categories = await db.Categories.AsNoTracking().Apply(new RestaurantCategories(id)).ToArrayAsync(ct);
        var foods = await db.Foods.AsNoTracking().Apply(new RestaurantMenu(id)).ToArrayAsync(ct);
        return new MenuRows(restaurant, categories, foods);
    }

    public Task<FoodRow?> FoodAsync(Guid id, CancellationToken ct)
        => db.Foods.AsNoTracking().Apply(new LiveFood(id))
            .Join(db.Restaurants.AsNoTracking().Apply(new VisibleRestaurants()), f => f.RestaurantId, r => r.Id, (f, r) => new FoodRow(r, f))
            .SingleOrDefaultAsync(ct);

}

internal sealed class VisibleRestaurants : Specification<Restaurant>
{
    public VisibleRestaurants() => Where(r => r.Status == RestaurantStatus.Active && r.DeletedAt == null);

    public VisibleRestaurants(RestaurantCriteria criteria, DateTimeOffset now) : this()
    {
        if (criteria.CityId is { } city)
        {
            Where(r => r.CityId == city);
        }

        if (criteria.Category is { } cuisine)
        {
            Where(r => r.Cuisines.Any(c => c.CuisineId == cuisine));
        }

        if (criteria.MinRating is { } rating)
        {
            Where(r => r.Rating >= rating);
        }

        foreach (var tag in criteria.Tags)
        {
            Where(r => EF.Property<string[]>(r, "_tags").Contains(tag));
        }

        if (criteria.OpenNow == true)
        {
            var local = TimeZoneInfo.ConvertTime(now, CatalogTime.Tehran);
            var day = WeeklySchedule.DayIndexOf(local.DayOfWeek);
            var time = TimeOnly.FromDateTime(local.DateTime);
            Where(r => r.IsOpenSwitch && (r.ForcedClosedUntil == null || r.ForcedClosedUntil <= now) && CatalogSql.ScheduledOpen(r.Schedule, day, time));
        }
    }
}

internal sealed class VisibleRestaurant : Specification<Restaurant>
{
    public VisibleRestaurant(Guid id) => Where(r => r.Id == id && r.Status == RestaurantStatus.Active && r.DeletedAt == null);
}

internal sealed class RestaurantCategories : Specification<MenuCategory>
{
    public RestaurantCategories(Guid id)
    {
        Where(c => c.RestaurantId == id);
        OrderBy(c => c.Sort);
        OrderBy(c => c.Id);
        Limit(MenuCategory.MaxPerRestaurant);
    }
}

internal sealed class RestaurantMenu : Specification<Food>
{
    public RestaurantMenu(Guid id)
    {
        Where(f => f.RestaurantId == id && f.DeletedAt == null);
        OrderBy(f => f.CreatedAt);
        OrderBy(f => f.Id);
        Limit(Food.MaxPerRestaurant);
    }
}

internal sealed class LiveFood : Specification<Food>
{
    public LiveFood(Guid id) => Where(f => f.Id == id && f.DeletedAt == null);
}

internal sealed class RestaurantPage : Specification<RestaurantRow>
{
    public RestaurantPage(string sort, ScorePosition? after, int count)
    {
        var descending = sort is "recommended" or "rating";
        if (after is { } cursor)
        {
            if (descending)
            {
                Where(r => r.Score < cursor.Score || (r.Score == cursor.Score && r.Restaurant.Id.CompareTo(cursor.Id) > 0));
            }
            else
            {
                Where(r => r.Score > cursor.Score || (r.Score == cursor.Score && r.Restaurant.Id.CompareTo(cursor.Id) > 0));
            }
        }

        if (descending)
        {
            OrderByDescending(r => r.Score);
        }
        else
        {
            OrderBy(r => r.Score);
        }

        OrderBy(r => r.Restaurant.Id);
        Limit(count);
    }
}

internal static class CatalogSql
{
    public static double DistanceKm(double lat, double lng, double originLat, double originLng)
        => throw new NotSupportedException("This method is mapped to a PostgreSQL function.");

    public static bool ScheduledOpen(WeeklySchedule schedule, int day, TimeOnly time)
        => throw new NotSupportedException("This method is mapped to a PostgreSQL function.");
}
