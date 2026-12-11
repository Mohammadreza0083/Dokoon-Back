using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Ordering;

namespace Dokoon.ContractTests;

public sealed class RestaurantOrderContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restaurant_order_and_list_match_the_contract(bool list)
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var placed = await OrderingTestData.PlaceAsync(data.Customer, data.Draft(), ct);
        placed.EnsureSuccessStatusCode();
        var id = (await OrderingTestData.JsonAsync(placed, ct)).GetProperty("order").GetProperty("id").GetGuid();
        var path = list ? "/v1/r/orders?tab=new" : $"/v1/r/orders/{id}";
        var body = JsonNode.Parse(await data.Manager.GetStringAsync(path, ct))!;
        var document = ContractDocument.Load("restaurant");

        if (list)
        {
            body["items"]!.AsArray().Count.ShouldBe(1);
            document.ValidateResponse("/r/orders", "get", "200", body).IsValid.ShouldBeTrue(body.ToJsonString());
        }
        else
        {
            document.Validate("Order", body).IsValid.ShouldBeTrue(body.ToJsonString());
        }
    }
}
