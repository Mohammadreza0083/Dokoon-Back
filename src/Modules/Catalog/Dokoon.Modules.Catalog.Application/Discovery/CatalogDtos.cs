using System.Text.Json.Serialization;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.SharedKernel.Text;
using Riok.Mapperly.Abstractions;

namespace Dokoon.Modules.Catalog.Application.Discovery;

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

/// <summary>Label is special or festival. Without an end, EndsAt is null.</summary>
public sealed record CustomerFoodDiscountDto(int Percent, string Label, DateTimeOffset? EndsAt);

public sealed record FoodDto
{
    public Guid Id { get; init; }
    public Guid RestaurantId { get; init; }
    public string Title { get; init; } = string.Empty;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Desc { get; init; }
    public long Price { get; init; }
    public long? OldPrice { get; init; }

    /// <summary>The discount that runs now; null when there is none.</summary>
    public CustomerFoodDiscountDto? Discount { get; init; }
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
    [MapProperty(nameof(Domain.Menu.Food.ReviewCount), nameof(FoodDto.Reviews))]
    [MapperIgnoreTarget(nameof(FoodDto.Discount))]
    internal static partial FoodDto Food(Food food);

    [MapProperty(nameof(OptionItem.Name), nameof(OptionItemDto.Title))]
    [MapProperty(nameof(OptionItem.Price), nameof(OptionItemDto.PriceDelta))]
    internal static partial OptionItemDto Option(OptionItem option);
}

public sealed class CatalogOptions
{
    public double MaxDeliveryKm { get; set; } = 8;
}

public sealed class CatalogPresentation(IDeliveryFeePolicy delivery, IFavoriteRestaurants favorites, IRestaurantHighlights? highlights = null,
    IGlobalFinancePolicy? finance = null, CatalogOptions? options = null, IFoodDiscounts? discounts = null)
{
    private readonly double _maxDeliveryKm = (options ?? new()).MaxDeliveryKm;

    public async Task<IReadOnlyList<CourierFeeTier>> CourierFeeTiersAsync(CancellationToken ct)
        => finance is null ? [] : (await finance.ReadAsync(ct)).CourierFeeTiers;

    public async Task<IReadOnlySet<Guid>?> FavoriteIdsAsync(Guid? customerId, IEnumerable<Guid> restaurantIds, CancellationToken ct)
        => customerId is { } id ? await favorites.FavoriteIdsAsync(id, restaurantIds.Distinct().ToArray(), ct) : null;


    /// <summary>
    /// Badges and offers. A restaurant with a discounted food gets "up to X% off", unless the admin wrote a campaign badge for it.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, RestaurantHighlight>> HighlightsAsync(IEnumerable<Restaurant> restaurants, DateTimeOffset now, CancellationToken ct)
    {
        var cities = restaurants.DistinctBy(r => r.Id).ToDictionary(r => r.Id, r => (Guid?)r.CityId);
        var result = highlights is null ? [] : new Dictionary<Guid, RestaurantHighlight>(await highlights.ForRestaurantsAsync(cities, ct));
        if (discounts is null || cities.Count == 0)
        {
            return result;
        }

        foreach (var (id, percent) in await discounts.HighestPercentAsync(cities.Keys, now, ct))
        {
            var current = result.GetValueOrDefault(id) ?? new RestaurantHighlight(id, null, null, null);
            if (current.BadgeText is null)
            {
                result[id] = current with { BadgeText = $"\u062A\u0627 {PersianText.FormatToman(percent)}\u066A \u062A\u062E\u0641\u06CC\u0641", BadgeTone = "red" };
            }
        }

        return result;
    }

    public RestaurantCardDto Card(Restaurant restaurant, double? distance, DateTimeOffset now, IReadOnlySet<Guid>? saved = null,
        IReadOnlyDictionary<Guid, RestaurantHighlight>? promotions = null, IReadOnlyList<CourierFeeTier>? tiers = null)
    {
        ArgumentNullException.ThrowIfNull(restaurant);
        var courier = restaurant.EffectiveCourierAt(now);
        var highlight = promotions?.GetValueOrDefault(restaurant.Id);
        return CatalogMapper.Card(restaurant) with
        {
            Rating = Math.Round(restaurant.Rating, 1, MidpointRounding.AwayFromZero),
            Fee = courier switch
            {
                "own" => restaurant.OwnCourierFee ?? delivery.FeeFor(restaurant),
                "loghmechi" when distance is { } away => CourierFeeTier.FeeAt(tiers, away) ?? delivery.FeeFor(restaurant),
                _ => null,
            },
            DistanceKm = distance is { } km ? Math.Round(km, 1) : null,
            Open = restaurant.IsOpenAt(now),
            OpensNext = restaurant.OpensNextAfter(now),
            IsFavorite = saved?.Contains(restaurant.Id) == true,
            Badge = highlight is { BadgeText: { } text, BadgeTone: { } tone } ? new RestaurantBadgeDto(text, tone) : null,
            Offer = highlight?.Offer,
            DeliveryProvider = courier switch { "own" => "RESTAURANT", "loghmechi" => "LOGHMECHI", _ => null },
            DeliveryAvailable = courier is not null && (distance is null || distance <= DeliveryRadiusKm(restaurant, courier)),
            PickupAvailable = restaurant.IsVisibleToCustomers,
        };
    }

    /// <summary>The same reach that the checkout enforces: the restaurant's own radius, otherwise the platform limit.</summary>
    public double DeliveryRadiusKm(Restaurant restaurant, string? courier)
    {
        ArgumentNullException.ThrowIfNull(restaurant);
        return courier == "own" && restaurant.OwnCourierRadiusKm is { } own ? own : _maxDeliveryKm;
    }

    public static FoodDto Food(Food food, bool allowExtras, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(food);
        var discount = food.DiscountAt(now);
        return CatalogMapper.Food(food) with
        {
            Price = discount?.Price ?? food.Price,
            Rating = Math.Round(food.Rating, 1, MidpointRounding.AwayFromZero),
            OldPrice = discount is null ? null : food.Price,
            Discount = discount is null ? null : new CustomerFoodDiscountDto(FoodDiscount.PercentOff(food.Price, discount.Price),
                discount.Label == DiscountLabel.Festival ? "festival" : "special", discount.EndsAt),
            OptionGroups = food.Groups.Where(g => allowExtras || !g.IsExtra).Select(g =>
                new OptionGroupDto(g.Id, g.Title, g.Required, g.Min, g.Max, g.IsExtra, g.Options.Select(CatalogMapper.Option).ToArray())).ToArray(),
        };
    }
}
