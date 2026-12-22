namespace Dokoon.Modules.Ordering.Contracts;

public sealed record DashboardOrder(Guid RestaurantId, string RestaurantName, DateTimeOffset PlacedAt, long? CollectedRevenue);

public interface IDashboardOrderReads
{
    IAsyncEnumerable<DashboardOrder> StreamAsync(Guid? cityId, DateTimeOffset from, DateTimeOffset until);
}
