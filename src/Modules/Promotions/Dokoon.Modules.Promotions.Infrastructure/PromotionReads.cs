using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Promotions.Application;
using Dokoon.Modules.Promotions.Application.Campaigns;
using Dokoon.Modules.Promotions.Application.Promos;
using Dokoon.Modules.Promotions.Domain.Promos;
using Dokoon.Modules.Promotions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class PromotionReads(PromotionsDbContext db, TimeProvider clock) : IPromotionReads
{
    public async Task<IReadOnlyList<PromoDto>> PromosAsync(Guid userId, Guid? cityId, bool hasPriorOrder, CancellationToken ct)
    {
        var activeReservations = db.PromoReservations.Where(reservation => reservation.Status == PromoReservation.Reserved
            || reservation.Status == PromoReservation.Consumed);
        var query = db.PublicPromosAt(clock.GetUtcNow())
            .Where(promo => (!promo.FirstOrderOnly || !hasPriorOrder)
                && activeReservations.Count(r => r.PromoId == promo.Id && r.UserId == userId) < promo.PerUserLimit
                && (promo.TotalLimit == null || activeReservations.Count(r => r.PromoId == promo.Id) < promo.TotalLimit));
        if (cityId is { } city)
        {
            query = query.Where(promo => promo.CityIds.Length == 0 || promo.CityIds.Contains(city));
        }

        return await query.OrderBy(promo => promo.EndsAt).ThenBy(promo => promo.Id)
            .Take(PageRequestValidator.MaxLimit)
            .Select(promo => new PromoDto(promo.Code, promo.Title, promo.Sub, promo.Badge, promo.EndsAt))
            .ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<CampaignDto>> CampaignsAsync(Guid? cityId, CancellationToken ct)
        => await db.ActiveCampaignsAt(clock.GetUtcNow(), cityId)
            .Take(PageRequestValidator.MaxLimit)
            .Select(c => new CampaignDto(c.Id, c.Title, c.Text, c.ImageUrl, c.RestaurantIds)).ToArrayAsync(ct);

    public Task<CampaignDto?> CampaignAsync(Guid id, CancellationToken ct)
        => db.ActiveCampaignsAt(clock.GetUtcNow())
            .Where(c => c.Id == id)
            .Select(c => new CampaignDto(c.Id, c.Title, c.Text, c.ImageUrl, c.RestaurantIds)).SingleOrDefaultAsync(ct);
}
