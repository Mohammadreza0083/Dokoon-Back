using Dokoon.Modules.Catalog.Application.Discovery;
using Dokoon.Modules.Promotions.Contracts;

namespace Dokoon.Modules.Catalog.Infrastructure;

public sealed class HomeBanners(ICampaignBanners campaigns) : IHomeBanners
{
    public async Task<IReadOnlyList<HomeBannerDto>> CurrentAsync(Guid? cityId, CancellationToken ct)
        => (await campaigns.ForHomeAsync(cityId, ct))
            .Select(banner => new HomeBannerDto(banner.Id, banner.Title, banner.Text, banner.ImageUrl, banner.RestaurantIds)).ToArray();
}
