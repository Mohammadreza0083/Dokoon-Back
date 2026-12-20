using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Api.IntegrationTests.Promotions;

namespace Dokoon.ContractTests;

public sealed class PromotionsContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task The_public_campaign_and_customer_promo_shapes_match_the_pinned_contract()
    {
        var ct = TestContext.Current.CancellationToken;
        var checkout = await new OrderingTestData(fx).CheckoutAsync(ct);
        var data = new PromotionTestData(fx);
        var city = checkout.City.CityId;
        await data.PromoAsync("CONTRACT", ct, cities: [city]);
        var campaign = await data.CampaignAsync("Customer campaign", city, checkout.Restaurant.Id, ct);
        var contract = ContractDocument.Load("customer");

        using var guest = fx.Api.Client();
        using var list = await guest.GetAsync($"/v1/campaigns?cityId={city}", ct);
        using var detail = await guest.GetAsync($"/v1/campaigns/{campaign}", ct);
        using var promos = await checkout.Customer.GetAsync($"/v1/promos?cityId={city}", ct);

        var listedCampaign = (await BodyAsync(list, ct)).AsArray().ShouldHaveSingleItem();
        var listedPromo = (await BodyAsync(promos, ct)).AsArray().ShouldHaveSingleItem();
        contract.Validate("Campaign", listedCampaign!).IsValid.ShouldBeTrue();
        contract.Validate("Campaign", await BodyAsync(detail, ct)).IsValid.ShouldBeTrue();
        contract.Validate("Promo", listedPromo!).IsValid.ShouldBeTrue();
    }

    private static async Task<JsonNode> BodyAsync(HttpResponseMessage response, CancellationToken ct)
    {
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
    }
}
