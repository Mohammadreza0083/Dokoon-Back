using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Catalog.Application.Discovery;

public sealed record RestaurantCriteria(Guid? CityId, GeoPoint? Point, Guid? Category, bool? OpenNow,
    bool? HasDiscount, double? MinRating, IReadOnlyList<string> Tags, IReadOnlyList<CourierFeeTier>? CourierFeeTiers = null,
    string? Text = null);

public sealed record RestaurantRow
{
    public required Restaurant Restaurant { get; init; }
    public double? DistanceKm { get; init; }
    public double Score { get; init; }
}
public sealed record RestaurantDetailsRow(Restaurant Restaurant, bool HasMenu);
public sealed record MenuRows(Restaurant Restaurant, IReadOnlyList<MenuCategory> Categories, IReadOnlyList<Food> Foods);
public sealed record FoodRow(Restaurant Restaurant, Food Food);

public interface ICatalogReads
{
    Task<IReadOnlyList<RestaurantRow>> RestaurantsAsync(RestaurantCriteria criteria, string sort, ScorePosition? after,
        int count, DateTimeOffset now, CancellationToken ct);
    Task<RestaurantDetailsRow?> RestaurantAsync(Guid id, CancellationToken ct);
    Task<MenuRows?> MenuAsync(Guid id, CancellationToken ct);
    Task<FoodRow?> FoodAsync(Guid id, CancellationToken ct);
}

public interface IFoodDiscounts
{
    /// <summary>The highest running percent off per restaurant; restaurants without a discounted food are left out.</summary>
    Task<IReadOnlyDictionary<Guid, int>> HighestPercentAsync(IReadOnlyCollection<Guid> restaurantIds, DateTimeOffset now, CancellationToken ct);
}

public interface IDeliveryFeePolicy
{
    long FeeFor(Restaurant restaurant);
}

public sealed class FixedDeliveryFeePolicy : IDeliveryFeePolicy
{
    public long FeeFor(Restaurant restaurant)
    {
        ArgumentNullException.ThrowIfNull(restaurant);
        return restaurant.DeliveryFee;
    }
}
