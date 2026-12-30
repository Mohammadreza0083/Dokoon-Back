using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Catalog.Domain;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.SharedKernel;
using Dokoon.SharedKernel.Text;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Catalog.Application.Discovery;

public sealed record ListRestaurantsQuery(double? Lat, double? Lng, Guid? Category, string? Sort, bool? OpenNow,
    bool? HasDiscount, double? MinRating, string[]? Tags, string? Cursor, int Limit, Guid? CustomerId, string? Q = null)
    : IQuery<Result<CursorPage<RestaurantCardDto>>>
{
    public const string DefaultSort = "recommended";
    public const int MaxTextLength = 80;
}

public sealed record GetRestaurantQuery(Guid Id, Guid? CustomerId) : IQuery<Result<RestaurantDto>>;
public sealed record GetMenuQuery(Guid Id) : IQuery<Result<IReadOnlyList<MenuCategoryDto>>>;
public sealed record GetFoodQuery(Guid Id) : IQuery<Result<FoodDto>>;

public sealed class ListRestaurantsValidator : AbstractValidator<ListRestaurantsQuery>
{
    public ListRestaurantsValidator()
    {
        RuleFor(q => q.Limit).InclusiveBetween(1, PageRequestValidator.MaxLimit);
        RuleFor(q => q.Sort).Must(sort => sort is null or "recommended" or "rating" or "eta" or "fee" or "distance");
        RuleFor(q => q.Lat).Must((q, lat) => ValidLocation(lat, q.Lng) && (q.Sort != "distance" || lat is not null));
        RuleFor(q => q.Q).MaximumLength(ListRestaurantsQuery.MaxTextLength);
        RuleFor(q => q.MinRating).Must(value => value is null or >= 0 and <= 5);
        RuleFor(q => q.Tags).Must(tags => tags is null || tags.Length <= 5
            && tags.All(tag => tag.Length is >= 1 and <= 40 && tag.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')));
    }

    public static bool ValidLocation(double? lat, double? lng)
        => (lat is null && lng is null) || (lat is >= -90 and <= 90 && lng is >= -180 and <= 180);
}

public sealed class GetRestaurantValidator : AbstractValidator<GetRestaurantQuery>
{
    public GetRestaurantValidator() => RuleFor(q => q.Id).NotEmpty();
}

public sealed class GetMenuValidator : AbstractValidator<GetMenuQuery>
{
    public GetMenuValidator() => RuleFor(q => q.Id).NotEmpty();
}

public sealed class GetFoodValidator : AbstractValidator<GetFoodQuery>
{
    public GetFoodValidator() => RuleFor(q => q.Id).NotEmpty();
}

public sealed record CatalogLocation(Guid? CityId, GeoPoint? Point);

public sealed class CatalogLocationResolver(IServiceAreaQuery areas)
{
    public async Task<Result<CatalogLocation>> ResolveAsync(double? lat, double? lng, Guid? cityId, CancellationToken ct)
    {
        if (lat is null || lng is null)
        {
            return new CatalogLocation(cityId, null);
        }

        var point = GeoPoint.Create(lat.Value, lng.Value);
        if (point.IsFailure)
        {
            return point.Error;
        }

        var servingCity = await areas.CityAtAsync(point.Value, ct);
        return servingCity is null ? CatalogErrors.OutOfZone : new CatalogLocation(servingCity, point.Value);
    }
}

public sealed class DiscoveryHandlers(ICatalogReads reads, CatalogPresentation presentation, CatalogLocationResolver locations, TimeProvider clock)
    : IQueryHandler<ListRestaurantsQuery, Result<CursorPage<RestaurantCardDto>>>,
      IQueryHandler<GetRestaurantQuery, Result<RestaurantDto>>,
      IQueryHandler<GetMenuQuery, Result<IReadOnlyList<MenuCategoryDto>>>,
      IQueryHandler<GetFoodQuery, Result<FoodDto>>
{
    public async ValueTask<Result<CursorPage<RestaurantCardDto>>> Handle(ListRestaurantsQuery query, CancellationToken cancellationToken)
    {
        var sort = query.Sort ?? ListRestaurantsQuery.DefaultSort;
        ScorePosition? after = null;
        if (query.Cursor is not null)
        {
            if (!ScoreCursorCodec.TryDecode(query.Cursor, sort, out var position))
            {
                return CommonErrors.BadRequest;
            }

            after = position;
        }

        var location = await locations.ResolveAsync(query.Lat, query.Lng, null, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        var now = clock.GetUtcNow();
        var tiers = await presentation.CourierFeeTiersAsync(cancellationToken);
        var text = PersianText.Normalize(query.Q ?? string.Empty);
        var criteria = new RestaurantCriteria(location.Value.CityId, location.Value.Point, query.Category,
            query.OpenNow, query.HasDiscount, query.MinRating, query.Tags?.Select(tag => tag.ToLowerInvariant()).ToArray() ?? [], tiers,
            text.Length == 0 ? null : text);
        var rows = await reads.RestaurantsAsync(criteria, sort, after, query.Limit + 1, now, cancellationToken);
        var page = rows.Take(query.Limit).ToArray();
        var saved = await presentation.FavoriteIdsAsync(query.CustomerId, page.Select(r => r.Restaurant.Id), cancellationToken);
        var highlights = await presentation.HighlightsAsync(page.Select(r => r.Restaurant), now, cancellationToken);
        var items = page.Select(r => presentation.Card(r.Restaurant, r.DistanceKm, now, saved, highlights, tiers)).ToArray();
        var cursor = rows.Count > query.Limit
            ? ScoreCursorCodec.Encode(new ScorePosition(sort, rows[query.Limit - 1].Score, rows[query.Limit - 1].Restaurant.Id))
            : null;
        return new CursorPage<RestaurantCardDto>(items, cursor);
    }

    public async ValueTask<Result<RestaurantDto>> Handle(GetRestaurantQuery query, CancellationToken cancellationToken)
    {
        var row = await reads.RestaurantAsync(query.Id, cancellationToken);
        if (row is null)
        {
            return CommonErrors.NotFound;
        }

        var now = clock.GetUtcNow();
        var saved = await presentation.FavoriteIdsAsync(query.CustomerId, [row.Restaurant.Id], cancellationToken);
        var highlights = await presentation.HighlightsAsync([row.Restaurant], now, cancellationToken);
        return new RestaurantDto(presentation.Card(row.Restaurant, null, now, saved, highlights), row.Restaurant, row.HasMenu, now);
    }

    public async ValueTask<Result<IReadOnlyList<MenuCategoryDto>>> Handle(GetMenuQuery query, CancellationToken cancellationToken)
    {
        var rows = await reads.MenuAsync(query.Id, cancellationToken);
        if (rows is null)
        {
            return CommonErrors.NotFound;
        }

        var now = clock.GetUtcNow();
        var foods = rows.Foods.ToLookup(f => f.CategoryId);
        return rows.Categories.Where(c => foods.Contains(c.Id)).Select(c =>
            new MenuCategoryDto(c.Id, c.Label, foods[c.Id].Select(f => CatalogPresentation.Food(f, rows.Restaurant.AllowExtras, now)).ToArray())).ToArray();
    }

    public async ValueTask<Result<FoodDto>> Handle(GetFoodQuery query, CancellationToken cancellationToken)
    {
        var row = await reads.FoodAsync(query.Id, cancellationToken);
        return row is null ? CommonErrors.NotFound : CatalogPresentation.Food(row.Food, row.Restaurant.AllowExtras, clock.GetUtcNow());
    }
}
