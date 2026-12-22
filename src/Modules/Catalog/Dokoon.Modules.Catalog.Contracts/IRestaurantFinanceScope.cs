namespace Dokoon.Modules.Catalog.Contracts;

public sealed record RestaurantDashboardCounts(int Online, int Total);

public interface IRestaurantFinanceScope
{
    Task<RestaurantDashboardCounts> CountsAsync(DateTimeOffset now, CancellationToken ct);
}
