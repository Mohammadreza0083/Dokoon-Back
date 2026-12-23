namespace Dokoon.Modules.Catalog.Contracts;

public sealed record RestaurantDashboardCounts(int Online, int Total);

public interface IRestaurantFinanceScope
{
    Task<RestaurantDashboardCounts> CountsAsync(Guid? cityId, DateTimeOffset now, CancellationToken ct);
}
