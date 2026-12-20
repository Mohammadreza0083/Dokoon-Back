using Dokoon.Modules.Promotions.Application.Campaigns;
using Dokoon.Modules.Promotions.Application.Promos;

namespace Dokoon.Modules.Promotions.Application;

public interface IPromotionReads
{
    Task<IReadOnlyList<PromoDto>> PromosAsync(Guid userId, Guid? cityId, bool hasPriorOrder, CancellationToken ct);
    Task<IReadOnlyList<CampaignDto>> CampaignsAsync(Guid? cityId, CancellationToken ct);
    Task<CampaignDto?> CampaignAsync(Guid id, CancellationToken ct);
}
