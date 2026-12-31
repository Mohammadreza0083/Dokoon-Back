using System.Text.Json.Serialization;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Catalog.Domain;
using Dokoon.Modules.Catalog.Domain.Cuisines;
using Dokoon.SharedKernel;
using Dokoon.SharedKernel.Text;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Catalog.Application.Discovery;

public sealed record HomeQuery(Guid? CityId, double? Lat, double? Lng, Guid? CustomerId) : IQuery<Result<HomeDto>>;
public sealed record SearchCatalogQuery(string? Q, double? Lat, double? Lng, Guid? CustomerId) : IQuery<Result<SearchDto>>;
public sealed record SearchSuggestionsQuery(Guid? CustomerId) : IQuery<Result<SearchSuggestionsDto>>;

public sealed record HomeDto(IReadOnlyList<HomeBannerDto> Banners, IReadOnlyList<HomeCategoryDto> Categories, IReadOnlyList<HomeSectionDto> Sections);
public sealed record HomeCategoryDto(Guid Id, string Title,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ImageUrl);
public sealed record HomeBannerDto(Guid Id, string Title, string Text, string ImageUrl, IReadOnlyList<Guid> RestaurantIds);
public sealed record HomeSectionDto(string Id, string Title, IReadOnlyList<RestaurantCardDto> Restaurants);
public sealed record SearchDto(IReadOnlyList<RestaurantCardDto> Restaurants, IReadOnlyList<FoodHitDto> Foods);
public sealed record FoodHitDto(FoodDto Food, RestaurantCardDto Restaurant);
public sealed record SearchSuggestionsDto(IReadOnlyList<string> Recent, IReadOnlyList<string> Popular);
public sealed record HomeLists(IReadOnlyList<RestaurantRow> TopRated, IReadOnlyList<RestaurantRow> Discounted, IReadOnlyList<RestaurantRow> New);
public sealed record SearchLists(IReadOnlyList<RestaurantRow> Restaurants, IReadOnlyList<SearchFoodHit> Foods);
public sealed record SearchFoodHit(FoodRow Row, double? DistanceKm);

public interface ICatalogExplore
{
    Task<IReadOnlyList<Cuisine>> CuisinesAsync(CancellationToken ct);
    Task<HomeLists> HomeAsync(CatalogLocation location, DateTimeOffset now, CancellationToken ct);
    Task<SearchLists> SearchAsync(string query, CatalogLocation location, CancellationToken ct);
    Task RecordAsync(string query, Guid? customerId, DateTimeOffset now, CancellationToken ct);
    Task<SearchSuggestionsDto> SuggestionsAsync(Guid? customerId, DateTimeOffset since, CancellationToken ct);
}

public interface IHomeBanners
{
    Task<IReadOnlyList<HomeBannerDto>> CurrentAsync(Guid? cityId, CancellationToken ct);
}

public sealed class HomeOptions
{
    public Dictionary<string, SectionOptions> Sections { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Most popular, discounted, newest. In use until settings name the section.</summary>
    private static readonly Dictionary<string, string> DefaultTitles = new(StringComparer.Ordinal)
    {
        ["top_rated"] = "\u0645\u062D\u0628\u0648\u0628\u200C\u062A\u0631\u06CC\u0646\u200C\u0647\u0627",
        ["discounted"] = "\u062A\u062E\u0641\u06CC\u0641\u200C\u062F\u0627\u0631\u0647\u0627",
        ["new"] = "\u062A\u0627\u0632\u0647\u200C\u0647\u0627",
    };

    public string Title(string id) => Sections.TryGetValue(id, out var section) && !string.IsNullOrWhiteSpace(section.Title)
        ? section.Title
        : DefaultTitles.GetValueOrDefault(id, string.Empty);

    public sealed class SectionOptions
    {
        public string Title { get; set; } = string.Empty;
    }
}

public sealed class HomeQueryValidator : AbstractValidator<HomeQuery>
{
    public HomeQueryValidator()
    {
        RuleFor(q => q.CityId).Must(id => id is null || id != Guid.Empty);
        RuleFor(q => q.Lat).Must((q, lat) => ListRestaurantsValidator.ValidLocation(lat, q.Lng));
    }
}

public sealed class SearchCatalogValidator : AbstractValidator<SearchCatalogQuery>
{
    public SearchCatalogValidator()
    {
        RuleFor(q => q.Q).MaximumLength(512);
        RuleFor(q => q.Lat).Must((q, lat) => ListRestaurantsValidator.ValidLocation(lat, q.Lng));
        RuleFor(q => q.CustomerId).Must(id => id is null || id != Guid.Empty);
    }
}

public sealed class SearchSuggestionsValidator : AbstractValidator<SearchSuggestionsQuery>
{
    public SearchSuggestionsValidator() => RuleFor(q => q.CustomerId).Must(id => id is null || id != Guid.Empty);
}

public sealed class ExploreHandlers(ICatalogExplore store, CatalogLocationResolver locations, CatalogPresentation presentation,
    IHomeBanners banners, HomeOptions settings, TimeProvider clock)
    : IQueryHandler<HomeQuery, Result<HomeDto>>,
      IQueryHandler<SearchCatalogQuery, Result<SearchDto>>,
      IQueryHandler<SearchSuggestionsQuery, Result<SearchSuggestionsDto>>
{
    public async ValueTask<Result<HomeDto>> Handle(HomeQuery query, CancellationToken cancellationToken)
    {
        var location = await locations.ResolveAsync(query.Lat, query.Lng, query.CityId, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        var now = clock.GetUtcNow();
        var cuisines = await store.CuisinesAsync(cancellationToken);
        var rows = await store.HomeAsync(location.Value, now, cancellationToken);
        var restaurants = rows.TopRated.Concat(rows.Discounted).Concat(rows.New).Select(r => r.Restaurant).ToArray();
        var saved = await presentation.FavoriteIdsAsync(query.CustomerId, restaurants.Select(r => r.Id), cancellationToken);
        var highlights = await presentation.HighlightsAsync(restaurants, now, cancellationToken);
        var tiers = await presentation.CourierFeeTiersAsync(cancellationToken);
        var sections = new List<HomeSectionDto>(3);
        AddSection("top_rated", rows.TopRated);
        AddSection("discounted", rows.Discounted);
        AddSection("new", rows.New);
        return new HomeDto(await banners.CurrentAsync(location.Value.CityId, cancellationToken),
            cuisines.Select(c => new HomeCategoryDto(c.Id, c.Title, c.ImageUrl)).ToArray(), sections);

        void AddSection(string id, IReadOnlyList<RestaurantRow> restaurants)
        {
            if (restaurants.Count > 0)
            {
                sections.Add(new HomeSectionDto(id, settings.Title(id), restaurants.Select(r => presentation.Card(r.Restaurant, r.DistanceKm, now, saved, highlights, tiers)).ToArray()));
            }
        }
    }

    public async ValueTask<Result<SearchDto>> Handle(SearchCatalogQuery query, CancellationToken cancellationToken)
    {
        var text = PersianText.Normalize(query.Q);
        if (text.Length is < 2 or > 60)
        {
            return CatalogErrors.QueryInvalid;
        }

        var location = await locations.ResolveAsync(query.Lat, query.Lng, null, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        var now = clock.GetUtcNow();
        var result = await store.SearchAsync(text, location.Value, cancellationToken);
        if (result.Restaurants.Count > 0 || result.Foods.Count > 0)
        {
            await store.RecordAsync(text, query.CustomerId, now, cancellationToken);
        }

        var restaurants = result.Restaurants.Select(r => r.Restaurant).Concat(result.Foods.Select(f => f.Row.Restaurant)).ToArray();
        var saved = await presentation.FavoriteIdsAsync(query.CustomerId, restaurants.Select(r => r.Id), cancellationToken);
        var highlights = await presentation.HighlightsAsync(restaurants, now, cancellationToken);
        var tiers = await presentation.CourierFeeTiersAsync(cancellationToken);
        return new SearchDto(result.Restaurants.Select(r => presentation.Card(r.Restaurant, r.DistanceKm, now, saved, highlights, tiers)).ToArray(),
            result.Foods.Select(f => new FoodHitDto(CatalogPresentation.Food(f.Row.Food, f.Row.Restaurant.AllowExtras, now),
                presentation.Card(f.Row.Restaurant, f.DistanceKm, now, saved, highlights, tiers))).ToArray());
    }

    public async ValueTask<Result<SearchSuggestionsDto>> Handle(SearchSuggestionsQuery query, CancellationToken cancellationToken)
        => await store.SuggestionsAsync(query.CustomerId, clock.GetUtcNow().AddDays(-7), cancellationToken);
}
