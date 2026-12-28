namespace Dokoon.Modules.Catalog.Contracts;

public sealed record RestaurantDashboardCounts(int Online, int Total);

public interface IRestaurantFinanceScope
{
    Task<RestaurantDashboardCounts> CountsAsync(Guid? cityId, DateTimeOffset now, CancellationToken ct);

    /// <summary>The restaurants that have their own cash debt cap; the others follow the platform default.</summary>
    Task<IReadOnlyDictionary<Guid, long>> DebtCapOverridesAsync(IReadOnlyCollection<Guid> restaurantIds, CancellationToken ct);
}
