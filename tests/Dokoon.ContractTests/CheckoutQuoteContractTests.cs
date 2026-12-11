using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Ordering;

namespace Dokoon.ContractTests;

public sealed class CheckoutQuoteContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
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
