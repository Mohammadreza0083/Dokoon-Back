using Dokoon.Modules.Promotions.Contracts;
using Dokoon.Modules.Promotions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class RestaurantHighlights(PromotionsDbContext db, TimeProvider clock) : IRestaurantHighlights
{
    public Task<IReadOnlyDictionary<Guid, RestaurantHighlight>> ForAsync(
        IReadOnlyCollection<Guid> restaurantIds, Guid? cityId, CancellationToken ct)
        => ForRestaurantsAsync(restaurantIds.Distinct().ToDictionary(id => id, _ => cityId), ct);

    public async Task<IReadOnlyDictionary<Guid, RestaurantHighlight>> ForRestaurantsAsync(
        IReadOnlyDictionary<Guid, Guid?> restaurantCities, CancellationToken ct)
    {
        var result = new Dictionary<Guid, RestaurantHighlight>();
        if (restaurantCities.Count == 0)
        {
            return result;
        }

        var ids = restaurantCities.Keys.ToArray();
        var now = clock.GetUtcNow();
        var badges = await db.ActiveCampaignsAt(now)
            .Where(c => c.RestaurantIds.Any(id => ids.Contains(id)) && c.BadgeText != null
                && (c.BadgeTone == "red" || c.BadgeTone == "amber" || c.BadgeTone == "green" || c.BadgeTone == "ink"))
            .Select(c => new { c.RestaurantIds, c.CityIds, c.BadgeText, c.BadgeTone }).ToArrayAsync(ct);
        var offers = await db.PublicPromosAt(now).Where(p => p.RestaurantIds.Any(id => ids.Contains(id)))
            .OrderByDescending(p => p.Value).ThenBy(p => p.EndsAt).ThenBy(p => p.Id)
            .Select(p => new { p.RestaurantIds, p.CityIds, p.Title }).ToArrayAsync(ct);

        foreach (var (id, cityId) in restaurantCities)
        {
            var badge = badges.FirstOrDefault(c => c.RestaurantIds.Contains(id) && InCity(c.CityIds, cityId));
            var offer = offers.FirstOrDefault(p => p.RestaurantIds.Contains(id) && InCity(p.CityIds, cityId));
            if (badge is not null || offer is not null)
            {
                result.Add(id, new RestaurantHighlight(id, badge?.BadgeText, badge?.BadgeTone, offer?.Title));
            }
        }

        return result;
    }

    private static bool InCity(Guid[] cities, Guid? cityId) => cities.Length == 0 || cityId is { } city && cities.Contains(city);
}
