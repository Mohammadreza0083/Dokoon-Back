using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Ordering;

namespace Dokoon.ContractTests;

public sealed class CustomerOrderContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Theory]
    [InlineData("Order")]
    [InlineData("OrderPage")]
    public async Task A_customer_order_response_matches_its_schema(string schema)
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var placed = await OrderingTestData.PlaceAsync(data.Customer, data.Draft(), ct);
        placed.EnsureSuccessStatusCode();
        var id = (await OrderingTestData.JsonAsync(placed, ct)).GetProperty("order").GetProperty("id").GetGuid();
        var path = schema == "Order" ? $"/v1/orders/{id}" : "/v1/orders?tab=active";
        var body = JsonNode.Parse(await data.Customer.GetStringAsync(path, ct))!;

        ContractDocument.Load("customer").Validate(schema, body).IsValid.ShouldBeTrue(body.ToJsonString());
    }
}
