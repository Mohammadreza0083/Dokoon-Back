using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class RestaurantFinanceScope(CatalogDbContext db) : IRestaurantFinanceScope
{
    public async Task<RestaurantDashboardCounts> CountsAsync(Guid? cityId, DateTimeOffset now, CancellationToken ct)
    {
        var local = TimeZoneInfo.ConvertTime(now, CatalogTime.Tehran);
        var day = WeeklySchedule.DayIndexOf(local.DayOfWeek);
        var time = TimeOnly.FromDateTime(local.DateTime);
        var restaurants = db.Restaurants.Where(restaurant => restaurant.DeletedAt == null
            && restaurant.Status != RestaurantStatus.Pending && (cityId == null || restaurant.CityId == cityId));
        var total = await restaurants.CountAsync(ct);
        var online = await restaurants.CountAsync(restaurant => restaurant.Status == RestaurantStatus.Active
            && restaurant.IsOpenSwitch && CatalogSql.ScheduledOpen(restaurant.Schedule, day, time), ct);
        return new RestaurantDashboardCounts(online, total);
    }

    public async Task<IReadOnlyDictionary<Guid, long>> DebtCapOverridesAsync(IReadOnlyCollection<Guid> restaurantIds, CancellationToken ct)
        => await db.Restaurants.AsNoTracking().Where(restaurant => restaurant.DebtCapOverride != null && restaurantIds.Contains(restaurant.Id))
            .ToDictionaryAsync(restaurant => restaurant.Id, restaurant => restaurant.DebtCapOverride!.Value, ct);
}
