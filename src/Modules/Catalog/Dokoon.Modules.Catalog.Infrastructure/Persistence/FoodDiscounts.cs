using Dokoon.Modules.Catalog.Application.Discovery;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class FoodDiscounts(CatalogDbContext db) : IFoodDiscounts
{
    public async Task<IReadOnlyDictionary<Guid, int>> HighestPercentAsync(IReadOnlyCollection<Guid> restaurantIds, DateTimeOffset now, CancellationToken ct)
    {
        // Whole-number division rounds down, like FoodDiscount.PercentOff.
        var rows = await db.Foods.AsNoTracking()
            .Where(f => restaurantIds.Contains(f.RestaurantId) && f.DeletedAt == null
                && f.Discount != null && (f.Discount.EndsAt == null || f.Discount.EndsAt > now))
            .GroupBy(f => f.RestaurantId)
            .Select(g => new { RestaurantId = g.Key, Percent = g.Max(f => (f.Price - f.Discount!.Price) * 100 / f.Price) })
            .ToArrayAsync(ct);
        return rows.ToDictionary(row => row.RestaurantId, row => (int)row.Percent);
    }
}
