using System.Net;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.SharedKernel;

namespace Dokoon.Api.IntegrationTests.Promotions;

public sealed class CampaignEndpointsTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Guests_get_only_active_campaigns_in_priority_order()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = new PromotionTestData(fx);
        var city = Ids.New();
        var restaurant = Ids.New();
        await data.CampaignAsync("Second", city, restaurant, ct, priority: 2);
        var first = await data.CampaignAsync("First", city, restaurant, ct);
        var expired = await data.CampaignAsync("Expired", city, restaurant, ct, expired: true);
        using var guest = fx.Api.Client();
        using var response = await guest.GetAsync($"/v1/campaigns?cityId={city}", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var campaigns = (await OrderingTestData.JsonAsync(response, ct)).EnumerateArray().ToArray();
        campaigns.Select(c => c.GetProperty("title").GetString()).ShouldBe(["First", "Second"]);
        using var detail = await guest.GetAsync($"/v1/campaigns/{first}", ct);
        detail.StatusCode.ShouldBe(HttpStatusCode.OK);
        var match = await OrderingTestData.JsonAsync(detail, ct);
        match.GetProperty("id").GetGuid().ShouldBe(first);
        match.GetProperty("text").GetString().ShouldBe("Campaign terms");
        match.GetProperty("imageUrl").GetString().ShouldBe("https://example.test/campaign.jpg");
        match.GetProperty("restaurantIds")[0].GetGuid().ShouldBe(restaurant);
        using var gone = await guest.GetAsync($"/v1/campaigns/{expired}", ct);
        await OrderingTestData.ErrorAsync(gone, HttpStatusCode.NotFound, "NOT_FOUND", ct);
    }
}
