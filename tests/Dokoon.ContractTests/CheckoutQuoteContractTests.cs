using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Ordering;

namespace Dokoon.ContractTests;

public sealed class CheckoutQuoteContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Guest_checkout_response_matches_Quote()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var guest = fx.Api.Client();
        using var response = await guest.PostAsJsonAsync(OrderingTestData.QuotePath, new
        {
            restaurantId = data.Restaurant.Id,
            lines = new[] { new { foodId = data.FoodId, qty = 1, optionIds = Array.Empty<Guid>() } },
            payMethod = "online",
        }, ct);
        response.EnsureSuccessStatusCode();
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;

        ContractDocument.Load("customer").Validate("Quote", body).IsValid.ShouldBeTrue(body.ToJsonString());
    }

    [Fact]
    public async Task Checkout_response_matches_Quote()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var response = await data.Customer.PostAsJsonAsync(OrderingTestData.QuotePath, data.Draft(), ct);
        response.EnsureSuccessStatusCode();
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;

        ContractDocument.Load("customer").Validate("Quote", body).IsValid.ShouldBeTrue(body.ToJsonString());
    }
}
