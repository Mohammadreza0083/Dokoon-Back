using System.Text.Json.Serialization;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Riok.Mapperly.Abstractions;

namespace Dokoon.Modules.Catalog.Application.Discovery;

public record RestaurantCardDto
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Sub { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CoverUrl { get; init; }
    public double Rating { get; init; }
    public int Reviews { get; init; }
    public int EtaMin { get; init; }
    public int EtaMax { get; init; }
    public long Fee { get; init; }
    public long MinOrder { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? DistanceKm { get; init; }
    public bool Open { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? OpensNext { get; init; }
    public bool IsFavorite { get; init; }
}

public sealed record RestaurantDto : RestaurantCardDto
{
    internal RestaurantDto(RestaurantCardDto card, Restaurant restaurant, bool hasMenu, DateTimeOffset now) : base(card)
    {
        Address = restaurant.AddressText;
        Location = new LocationDto(restaurant.Lat, restaurant.Lng);
        Hours = restaurant.Schedule.TodayText(now, CatalogTime.Tehran);
        Phone = restaurant.Phone;
        AllowExtras = restaurant.AllowExtras;
        AllowCash = restaurant.AllowCash;
        HasMenu = hasMenu;
    }

    public string Address { get; }
    public LocationDto Location { get; }
    public string Hours { get; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Phone { get; }
    public bool AllowExtras { get; }
    public bool AllowCash { get; }
    public bool HasMenu { get; }
}

public sealed record LocationDto(double Lat, double Lng);
public sealed record MenuCategoryDto(Guid Id, string Title, IReadOnlyList<FoodDto> Foods);
public sealed record OptionGroupDto(Guid Id, string Title, bool Required, int Min, int Max, bool IsExtra, IReadOnlyList<OptionItemDto> Options);
public sealed record OptionItemDto(Guid Id, string Title, long PriceDelta, bool Available);

public sealed record FoodDto
{
    public Guid Id { get; init; }
    public Guid RestaurantId { get; init; }
    public string Title { get; init; } = string.Empty;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Desc { get; init; }
    public long Price { get; init; }
    public long? OldPrice { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ImageUrl { get; init; }
    public bool Available { get; init; }
    public double Rating { get; init; }
    public int Reviews { get; init; }
    public IReadOnlyList<OptionGroupDto> OptionGroups { get; init; } = [];
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.None)]
internal static partial class CatalogMapper
{
    [MapProperty(nameof(Restaurant.ReviewCount), nameof(RestaurantCardDto.Reviews))]
    internal static partial RestaurantCardDto Card(Restaurant restaurant);

    [MapProperty(nameof(Domain.Menu.Food.Name), nameof(FoodDto.Title))]
    [MapProperty(nameof(Domain.Menu.Food.Description), nameof(FoodDto.Desc))]
    [MapProperty(nameof(Domain.Menu.Food.PhotoUrl), nameof(FoodDto.ImageUrl))]
    internal static partial FoodDto Food(Food food);

    [MapProperty(nameof(OptionItem.Name), nameof(OptionItemDto.Title))]
    [MapProperty(nameof(OptionItem.Price), nameof(OptionItemDto.PriceDelta))]
    internal static partial OptionItemDto Option(OptionItem option);
}

public sealed class CatalogPresentation(IDeliveryFeePolicy delivery)
{
    public RestaurantCardDto Card(Restaurant restaurant, double? distance, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(restaurant);
        return CatalogMapper.Card(restaurant) with
        {
            Fee = delivery.FeeFor(restaurant),
            DistanceKm = distance is { } km ? Math.Round(km, 1) : null,
            Open = restaurant.IsOpenAt(now),
            OpensNext = restaurant.OpensNextAfter(now),
        };
    }

    public static FoodDto Food(Food food, bool allowExtras, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(food);
        var discount = food.DiscountAt(now);
        return CatalogMapper.Food(food) with
        {
            Price = discount?.Price ?? food.Price,
            OldPrice = discount is null ? null : food.Price,
            OptionGroups = food.Groups.Where(g => allowExtras || !g.IsExtra).Select(g =>
                new OptionGroupDto(g.Id, g.Title, g.Required, g.Min, g.Max, g.IsExtra, g.Options.Select(CatalogMapper.Option).ToArray())).ToArray(),
        };
    }
}
