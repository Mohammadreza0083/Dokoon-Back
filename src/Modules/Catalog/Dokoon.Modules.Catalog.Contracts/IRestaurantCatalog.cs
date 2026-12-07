using Dokoon.SharedKernel;

namespace Dokoon.Modules.Catalog.Contracts;

/// <summary>Catalog visibility and checkout snapshots for other modules.</summary>
public interface IRestaurantCatalog
{
    /// <summary>Active and not deleted: what customers may see.</summary>
    Task<bool> IsVisibleAsync(Guid restaurantId, CancellationToken ct);

    Task<RestaurantCheckoutSnapshot?> GetForCheckoutAsync(Guid restaurantId, CancellationToken ct);

    Task<IReadOnlyList<FoodCheckoutSnapshot>> FoodsForCheckoutAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
}

public sealed record RestaurantCheckoutSnapshot(Guid Id, Guid CityId, GeoPoint Location, bool Open, bool AllowCash,
    bool AllowExtras, long DeliveryFee, long MinOrder, int EtaMin, int EtaMax, decimal CommissionPercent);

public sealed record FoodCheckoutSnapshot(Guid Id, Guid RestaurantId, string Name, long BasePrice, long Price, bool Available,
    IReadOnlyList<CheckoutOptionGroup> Groups);

public sealed record CheckoutOptionGroup(Guid Id, string Title, int Min, int Max, IReadOnlyList<CheckoutOption> Options);

public sealed record CheckoutOption(Guid Id, string Name, long PriceDelta, bool Available);
