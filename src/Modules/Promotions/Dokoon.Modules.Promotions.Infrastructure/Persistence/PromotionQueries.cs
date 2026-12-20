using Dokoon.Modules.Promotions.Domain.Campaigns;
using Dokoon.Modules.Promotions.Domain.Promos;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Promotions.Infrastructure.Persistence;

internal static class PromotionQueries
{
    internal static IQueryable<PromoCode> PublicPromosAt(this PromotionsDbContext db, DateTimeOffset now)
        => db.PromoCodes.AsNoTracking().Where(p => p.Active && p.Visibility == "public" && p.StartsAt <= now && now < p.EndsAt);

    internal static IQueryable<Campaign> ActiveCampaignsAt(this PromotionsDbContext db, DateTimeOffset now, Guid? cityId = null)
    {
        var query = db.Campaigns.AsNoTracking().Where(Campaign.ActiveAt(now));
        if (cityId is { } city)
        {
            query = query.Where(c => c.CityIds.Length == 0 || c.CityIds.Contains(city));
        }

        return query.OrderBy(c => c.Priority).ThenByDescending(c => c.StartsAt).ThenBy(c => c.Id);
    }
}
