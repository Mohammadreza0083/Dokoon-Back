using System.Net;
using Dokoon.Api.IntegrationTests.Ordering;

namespace Dokoon.Api.IntegrationTests.Promotions;

public sealed class PromoEndpointsTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task The_list_requires_a_customer_and_excludes_hidden_expired_and_used_codes()
    {
        var ct = TestContext.Current.CancellationToken;
        var draft = await new OrderingTestData(fx).CheckoutAsync(ct);
        var data = new PromotionTestData(fx);
        Guid[] cities = [draft.City.CityId];
        await data.PromoAsync("VISIBLE", ct, cities: cities);
        await data.PromoAsync("HIDDEN", ct, cities: cities, visibility: "hidden");
        await data.PromoAsync("EXPIRED", ct, cities: cities, expired: true);
        await data.PromoAsync("USED", ct, cities: cities);
        using var order = await OrderingTestData.PlaceAsync(draft.Customer, draft.Draft(promoCode: "USED"), ct);
        order.StatusCode.ShouldBe(HttpStatusCode.Created);

        var path = $"/v1/promos?cityId={draft.City.CityId}";
        using var guest = fx.Api.Client();
        using var unauthorized = await guest.GetAsync(path, ct);
        unauthorized.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var response = await draft.Customer.GetAsync(path, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var promo = (await OrderingTestData.JsonAsync(response, ct)).EnumerateArray().ToArray().ShouldHaveSingleItem();
        promo.GetProperty("code").GetString().ShouldBe("VISIBLE");
        promo.GetProperty("title").GetString().ShouldBe("Test offer");
        promo.GetProperty("sub").GetString().ShouldBe("Offer terms");
        promo.GetProperty("badge").GetString().ShouldBe("Deal");
        promo.GetProperty("expiresAt").GetDateTimeOffset().ShouldBeGreaterThan(TimeProvider.System.GetUtcNow());
    }
}
