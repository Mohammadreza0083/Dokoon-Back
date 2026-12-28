using Dokoon.Modules.Catalog.Application.Admin;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.SharedKernel.Text;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class AdminRestaurants(CatalogDbContext db) : IAdminRestaurants
{
    public async Task<(int Total, IReadOnlyList<Restaurant> Rows)> ListAsync(Guid? cityId, string? status, string? search,
        DateTimeOffset now, int skip, int take, CancellationToken ct)
    {
        var rows = Scope(cityId).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var normalized = PersianText.Normalize(search);
            rows = rows.Where(row => row.SearchText.Contains(normalized));
        }

        if (status == "online")
        {
            var local = TimeZoneInfo.ConvertTime(now, CatalogTime.Tehran);
            var day = WeeklySchedule.DayIndexOf(local.DayOfWeek);
            var time = TimeOnly.FromDateTime(local.DateTime);
            rows = rows.Where(row => row.Status == RestaurantStatus.Active && row.IsOpenSwitch
                && (row.ForcedClosedUntil == null || row.ForcedClosedUntil <= now)
                && CatalogSql.ScheduledOpen(row.Schedule, day, time));
        }
        else if (status is "active" or "suspended")
        {
            var selected = status == "active" ? RestaurantStatus.Active : RestaurantStatus.Suspended;
            rows = rows.Where(row => row.Status == selected);
        }

        var total = await rows.CountAsync(ct);
        var page = await rows.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip(skip).Take(take).ToArrayAsync(ct);
        return (total, page);
    }

    public Task<Restaurant?> FindAsync(Guid id, Guid? cityId, bool track, CancellationToken ct)
    {
        var rows = Scope(cityId);
        return (track ? rows : rows.AsNoTracking()).SingleOrDefaultAsync(row => row.Id == id, ct);
    }

    public async Task<(int Total, IReadOnlyList<AdminFinanceOverrideRow> Rows)> ListFinanceOverridesAsync(string? search,
        int skip, int take, CancellationToken ct)
    {
        var rows = Scope(null).AsNoTracking().Where(row => row.CommissionRateOverride != null || row.DebtCapOverride != null);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var normalized = PersianText.Normalize(search);
            rows = rows.Where(row => row.SearchText.Contains(normalized));
        }

        var total = await rows.CountAsync(ct);
        var page = await rows.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip(skip).Take(take)
            .Select(row => new AdminFinanceOverrideRow(row.Id, row.Name, row.CityId, row.CommissionRateOverride, row.DebtCapOverride))
            .ToArrayAsync(ct);
        return (total, page);
    }

    public async Task<IReadOnlyList<AdminMenuCategory>> CategoriesAsync(Guid restaurantId, CancellationToken ct)
        => await db.Categories.Where(category => category.RestaurantId == restaurantId)
            .OrderBy(category => category.Sort).ThenBy(category => category.Id)
            .Select(category => new AdminMenuCategory(category.Label,
                db.Foods.Count(food => food.CategoryId == category.Id && food.RestaurantId == restaurantId && food.DeletedAt == null)))
            .ToArrayAsync(ct);

    private IQueryable<Restaurant> Scope(Guid? cityId)
        => db.Restaurants.Where(row => row.DeletedAt == null && row.Status != RestaurantStatus.Pending
            && (cityId == null || row.CityId == cityId));
}
