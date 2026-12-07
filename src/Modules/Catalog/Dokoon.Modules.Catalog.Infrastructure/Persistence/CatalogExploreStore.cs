using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Catalog.Application.Discovery;
using Dokoon.Modules.Catalog.Domain.Cuisines;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class CatalogExploreStore(CatalogDbContext db, IOptions<CatalogOptions> options) : ICatalogExplore
{
    private const int SectionSize = 10;

    public async Task<IReadOnlyList<Cuisine>> CuisinesAsync(CancellationToken ct)
        => await db.Cuisines.AsNoTracking().Apply(new ActiveCuisines()).ToArrayAsync(ct);

    public async Task<HomeLists> HomeAsync(CatalogLocation location, DateTimeOffset now, CancellationToken ct)
    {
        var source = VisibleAt(location);
        var top = await Cards(source.Apply(new SectionByRating()), location.Point).ToArrayAsync(ct);
        var discounted = await Cards(source.Where(r => db.Foods.Any(f => f.RestaurantId == r.Id && f.DeletedAt == null
            && f.Discount != null && (f.Discount.EndsAt == null || f.Discount.EndsAt > now))).Apply(new SectionByRating()),
            location.Point).ToArrayAsync(ct);
        var recent = await Cards(source.Apply(new NewRestaurants(now.AddDays(-30))), location.Point).ToArrayAsync(ct);
        return new HomeLists(top, discounted, recent);
    }

    public async Task<SearchLists> SearchAsync(string query, CatalogLocation location, CancellationToken ct)
    {
        var source = VisibleAt(location);
        var restaurants = await Cards(source.Apply(new MatchingRestaurants(query)), location.Point).ToArrayAsync(ct);
        var queryable = db.Foods.AsNoTracking().Where(f => f.DeletedAt == null)
            .Join(source, f => f.RestaurantId, r => r.Id, (food, restaurant) => new MatchingFood { Food = food, Restaurant = restaurant })
            .Apply(new MatchingFoods(query));
        var point = location.Point;
        var foods = await (point is null
            ? queryable.Select(hit => new SearchFoodHit(new FoodRow(hit.Restaurant, hit.Food), null))
            : queryable.Select(hit => new SearchFoodHit(new FoodRow(hit.Restaurant, hit.Food),
                CatalogSql.DistanceKm(hit.Restaurant.Lat, hit.Restaurant.Lng, point.Lat, point.Lng)))).ToArrayAsync(ct);
        return new SearchLists(restaurants, foods);
    }

    public async Task RecordAsync(string query, Guid? customerId, DateTimeOffset now, CancellationToken ct)
        => await db.Database.ExecuteSqlAsync($"""
            INSERT INTO catalog.search_queries (id, user_id, text, created_at)
            VALUES ({Ids.New()}, {customerId}::uuid, {query}, {now})
            """, ct);

    public async Task<SearchSuggestionsDto> SuggestionsAsync(Guid? customerId, DateTimeOffset since, CancellationToken ct)
    {
        var recent = customerId is { } id
            ? await db.Database.SqlQuery<string>($"""
                SELECT text AS "Value" FROM catalog.search_queries WHERE user_id = {id}
                GROUP BY text ORDER BY MAX(created_at) DESC, text LIMIT 10
                """).ToArrayAsync(ct)
            : [];
        var popular = await db.Database.SqlQuery<string>($"""
            SELECT text AS "Value" FROM catalog.search_queries
            WHERE created_at >= {since} AND user_id IS NOT NULL
            GROUP BY text HAVING COUNT(DISTINCT user_id) >= 3
            ORDER BY COUNT(DISTINCT user_id) DESC, MAX(created_at) DESC, text LIMIT 10
            """).ToArrayAsync(ct);
        return new SearchSuggestionsDto(recent, popular);
    }

    private IQueryable<Restaurant> VisibleAt(CatalogLocation location)
    {
        var query = db.Restaurants.AsNoTracking().Apply(new VisibleRestaurants());
        if (location.CityId is { } cityId)
        {
            query = query.Where(r => r.CityId == cityId);
        }

        if (location.Point is { } point)
        {
            var maxKm = options.Value.MaxDeliveryKm;
            query = query.Where(r => CatalogSql.DistanceKm(r.Lat, r.Lng, point.Lat, point.Lng) <= maxKm);
        }

        return query;
    }

    private static IQueryable<RestaurantRow> Cards(IQueryable<Restaurant> rows, GeoPoint? point)
        => point is null
            ? rows.Select(r => new RestaurantRow { Restaurant = r })
            : rows.Select(r => new RestaurantRow { Restaurant = r, DistanceKm = CatalogSql.DistanceKm(r.Lat, r.Lng, point.Lat, point.Lng) });

    private sealed class ActiveCuisines : Specification<Cuisine>
    {
        public ActiveCuisines()
        {
            Where(c => c.IsActive);
            OrderBy(c => c.Sort);
            OrderBy(c => c.Id);
        }
    }

    private sealed class SectionByRating : Specification<Restaurant>
    {
        public SectionByRating()
        {
            OrderByDescending(r => r.Rating);
            OrderBy(r => r.Id);
            Limit(SectionSize);
        }
    }

    private sealed class NewRestaurants : Specification<Restaurant>
    {
        public NewRestaurants(DateTimeOffset since)
        {
            Where(r => r.CreatedAt >= since);
            OrderByDescending(r => r.CreatedAt);
            OrderByDescending(r => r.Id);
            Limit(SectionSize);
        }
    }

    private sealed class MatchingRestaurants : Specification<Restaurant>
    {
        public MatchingRestaurants(string query)
        {
            Where(r => r.SearchText.Contains(query) || EF.Functions.TrigramsAreSimilar(r.SearchText, query));
            OrderByDescending(r => EF.Functions.TrigramsSimilarity(r.SearchText, query));
            OrderBy(r => r.Id);
            Limit(10);
        }
    }

    private sealed record MatchingFood
    {
        public required Food Food { get; init; }
        public required Restaurant Restaurant { get; init; }
    }

    private sealed class MatchingFoods : Specification<MatchingFood>
    {
        public MatchingFoods(string query)
        {
            Where(hit => hit.Food.SearchText.Contains(query) || EF.Functions.TrigramsAreSimilar(hit.Food.SearchText, query));
            OrderByDescending(hit => EF.Functions.TrigramsSimilarity(hit.Food.SearchText, query));
            OrderBy(hit => hit.Food.Id);
            Limit(20);
        }
    }
}

public sealed class DeleteCatalogSearchHistory(CatalogDbContext db) : IIntegrationEventConsumer<SubjectSuspended>
{
    public async Task HandleAsync(SubjectSuspended integrationEvent, CancellationToken ct)
    {
        if (integrationEvent.Reason == SuspensionReasons.AccountDeleted)
        {
            await db.Database.ExecuteSqlAsync($"DELETE FROM catalog.search_queries WHERE user_id = {integrationEvent.UserId}", ct);
        }
    }
}
