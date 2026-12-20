using Dokoon.Modules.Promotions.Domain.Campaigns;

namespace Dokoon.Modules.Promotions.Tests;

public sealed class CampaignTests
{
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void The_campaign_is_active_from_its_start_inclusive_to_its_end_exclusive(int hoursAfterStart, bool expected)
    {
        var start = new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);
        var campaign = new Campaign();
        typeof(Campaign).GetProperty(nameof(Campaign.StartsAt))!.SetValue(campaign, start);
        typeof(Campaign).GetProperty(nameof(Campaign.EndsAt))!.SetValue(campaign, start.AddHours(2));

        Campaign.ActiveAt(start.AddHours(hoursAfterStart)).Compile()(campaign).ShouldBe(expected);
    }
}
