using Dokoon.Modules.Finance.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Catalog.Contracts;

/// <summary>Catalog visibility and checkout snapshots for other modules.</summary>
public interface IRestaurantCatalog
{
    Task<Guid[]> RestaurantsInCityAsync(Guid cityId, CancellationToken ct);

    Task<bool> DeliversToAsync(Guid restaurantId, GeoPoint point, CancellationToken ct);

    Task<Guid?> RestaurantOfManagerAsync(Guid managerUserId, CancellationToken ct);

    Task<FoodReviewTarget?> FoodForReviewAsync(Guid foodId, CancellationToken ct);

    Task<RestaurantOrderInfo?> OrderInfoAsync(Guid restaurantId, CancellationToken ct);

    /// <summary>Active and not deleted: what customers may see.</summary>
    Task<bool> IsVisibleAsync(Guid restaurantId, CancellationToken ct);

    Task<RestaurantCheckoutSnapshot?> GetForCheckoutAsync(Guid restaurantId, CancellationToken ct);

    Task<IReadOnlyList<FoodCheckoutSnapshot>> FoodsForCheckoutAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
}

public sealed record RestaurantOrderInfo(string Name, string Phone, GeoPoint Location, string Address);

public sealed record RestaurantCheckoutSnapshot(Guid Id, Guid CityId, GeoPoint Location, bool Open, bool AllowCash,
    bool AllowExtras, long DeliveryFee, long MinOrder, int EtaMin, int EtaMax, decimal CommissionPercent, string DefaultCourier = "loghmechi", long? DebtCapOverride = null,
    bool DeliveryAvailable = true, string? EffectiveCourier = null, double? DeliveryRadiusKm = null,
    IReadOnlyList<CourierFeeTier>? CourierFeeTiers = null, decimal CourierCommissionRate = 0, long? LoghmechiBaseFee = null)
{
    public string? CourierForDelivery => DeliveryAvailable ? EffectiveCourier ?? DefaultCourier : null;

    /// <summary>Applies the distance tiers to the fee. They cover the Dokoon courier only; without tiers the restaurant fee stays.</summary>
    public RestaurantCheckoutSnapshot DeliveringTo(GeoPoint destination)
        => CourierForDelivery == "loghmechi" ? this with { DeliveryFee = LoghmechiFeeAt(destination) } : this;

    /// <summary>The platform courier price even when this restaurant uses its own courier and fee.</summary>
    public long LoghmechiFeeAt(GeoPoint destination, GeoPoint? origin = null)
        => CourierFeeTier.FeeAt(CourierFeeTiers, (origin ?? Location).DistanceKmTo(destination)) ?? LoghmechiBaseFee ?? DeliveryFee;
}

public sealed record FoodCheckoutSnapshot(Guid Id, Guid RestaurantId, string Name, long BasePrice, long Price, bool Available,
    IReadOnlyList<CheckoutOptionGroup> Groups);

public sealed record CheckoutOptionGroup(Guid Id, string Title, int Min, int Max, IReadOnlyList<CheckoutOption> Options);

public sealed record CheckoutOption(Guid Id, string Name, long PriceDelta, bool Available);
