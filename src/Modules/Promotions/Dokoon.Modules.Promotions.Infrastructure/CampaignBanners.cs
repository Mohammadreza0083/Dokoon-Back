using Dokoon.Modules.Promotions.Contracts;
using Dokoon.Modules.Promotions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class CampaignBanners(PromotionsDbContext db, TimeProvider clock) : ICampaignBanners
{
    public async Task<IReadOnlyList<CampaignBanner>> ForHomeAsync(Guid? cityId, CancellationToken ct)
    {
        var campaigns = db.ActiveCampaignsAt(clock.GetUtcNow(), cityId).Where(c => c.ShowOnHome);
        if (cityId is null)
        {
            campaigns = campaigns.Where(c => c.CityIds.Length == 0);
        }

        return await campaigns.Take(10)
            .Select(c => new CampaignBanner(c.Id, c.Title, c.Text, c.ImageUrl, c.RestaurantIds)).ToArrayAsync(ct);
    }
}
