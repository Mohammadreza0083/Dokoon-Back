using Dokoon.Modules.Promotions.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Promotions;

internal sealed class PromotionTestData(ApiStackFixture fx)
{
    public PromotionsDbContext Db() => PromotionsDbContext.Create(fx.AppConnection);

    public async Task<Guid> PromoAsync(string code, CancellationToken ct, string kind = "fixed", long value = 30_000,
        long? cap = null, bool first = false, string visibility = "public", bool expired = false, int? total = null,
        Guid[]? restaurants = null, Guid[]? cities = null, string title = "Test offer")
    {
        await using var db = Db();
        var id = Ids.New();
        var now = TimeProvider.System.GetUtcNow();
        restaurants ??= [];
        cities ??= [];
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO promotions.promo_codes
                (id, code, kind, value, max_discount, min_items_total, starts_at, ends_at, total_limit,
                 per_user_limit, first_order_only, restaurant_ids, city_ids, visibility, title, sub, badge, funded_by, active)
            VALUES ({id}, {code}, {kind}, {value}, {cap}, 0, {now.AddDays(-2)}, {now.AddDays(expired ? -1 : 1)}, {total},
                    1, {first}, {restaurants}, {cities}, {visibility}, {title}, 'Offer terms', 'Deal', 'platform', true)
            """, ct);
        return id;
    }

    public async Task<Guid> CampaignAsync(string title, Guid city, Guid restaurant, CancellationToken ct,
        bool home = true, bool expired = false, int priority = 1)
    {
        await using var db = Db();
        var id = Ids.New();
        var now = TimeProvider.System.GetUtcNow();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO promotions.campaigns
                (id, title, text, image_url, restaurant_ids, city_ids, starts_at, ends_at,
                 show_on_home, priority, badge_text, badge_tone)
            VALUES ({id}, {title}, 'Campaign terms', 'https://example.test/campaign.jpg', {new[] { restaurant }},
                    {new[] { city }}, {now.AddDays(-2)}, {now.AddDays(expired ? -1 : 1)}, {home}, {priority}, {title}, 'amber')
            """, ct);
        return id;
    }
}
