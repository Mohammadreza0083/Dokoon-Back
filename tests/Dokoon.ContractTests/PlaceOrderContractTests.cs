using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Ordering;

namespace Dokoon.ContractTests;

public sealed class PlaceOrderContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Creation_response_matches_CreateOrderResult()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var response = await OrderingTestData.PlaceAsync(data.Customer, data.Draft(), ct);
        response.EnsureSuccessStatusCode();
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;

        ContractDocument.Load("customer").Validate("CreateOrderResult", body).IsValid.ShouldBeTrue(body.ToJsonString());
    }
}
