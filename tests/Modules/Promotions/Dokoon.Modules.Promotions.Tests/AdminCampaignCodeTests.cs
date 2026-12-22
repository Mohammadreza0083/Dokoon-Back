using Dokoon.Modules.Promotions.Domain.Promos;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Promotions.Tests;

public sealed class AdminCampaignCodeTests
{
    [Fact]
    public void Campaign_code_with_a_scope_and_expiry_calculates_discount()
    {
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var city = Ids.New();
        var created = PromoCode.CreateCampaign("CAMPAIGN20", "percent", 20, 15_000, 0, 100, 1, now, now.AddDays(1), city);

        created.IsSuccess.ShouldBeTrue();
        created.Value.CityIds.ShouldBe(new[] { city });
        created.Value.DiscountFor(100_000).ShouldBe(15_000);
        created.Value.SetActive(false, now).IsSuccess.ShouldBeTrue();
        created.Value.Active.ShouldBeFalse();
        created.Value.SetActive(true, now.AddDays(1)).IsFailure.ShouldBeTrue();
    }
}
