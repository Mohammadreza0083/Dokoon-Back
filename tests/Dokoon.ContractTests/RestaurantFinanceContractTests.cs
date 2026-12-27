using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Ordering;

namespace Dokoon.ContractTests;

public sealed class RestaurantFinanceContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Report_and_settlement_list_use_the_restaurant_contract()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        var document = ContractDocument.Load("restaurant");

        var report = JsonNode.Parse(await manager.GetStringAsync("/v1/r/reports?period=week", ct))!;
        document.ValidateResponse("/r/reports", "get", "200", report).IsValid.ShouldBeTrue(report.ToJsonString());
        var settlements = JsonNode.Parse(await manager.GetStringAsync("/v1/r/settlements", ct))!;
        document.ValidateResponse("/r/settlements", "get", "200", settlements).IsValid.ShouldBeTrue(settlements.ToJsonString());
    }
}
