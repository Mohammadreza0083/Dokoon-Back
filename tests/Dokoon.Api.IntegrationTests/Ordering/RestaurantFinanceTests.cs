using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class RestaurantFinanceTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Own_courier_cash_is_counted_once_and_statements_are_private()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        await FulfillmentOrderTestData.UseOwnCourierAsync(manager, ct);
        using var placed = await OrderingTestData.PlaceAsync(customer, data.Draft(), ct);
        placed.EnsureSuccessStatusCode();
        var order = (await OrderingTestData.JsonAsync(placed, ct)).GetProperty("order");
        var orderId = order.GetProperty("id").GetGuid();
        await FulfillmentOrderTestData.ActionAsync(manager, orderId, "accept", new { prepMinutes = 20 }, ct);
        await FulfillmentOrderTestData.ActionAsync(manager, orderId, "ready", new { courier = "own" }, ct);
        await FulfillmentOrderTestData.ActionAsync(manager, orderId, "handover", new { }, ct);
        using var delivered = await FulfillmentOrderTestData.DeliverAsync(manager, orderId, new { cashCollected = 150_000 }, ct);
        delivered.EnsureSuccessStatusCode();

        var report = await manager.GetFromJsonAsync<JsonElement>("/v1/r/reports?period=today", ct);
        report.GetProperty("orders").GetInt32().ShouldBe(1);
        report.GetProperty("topFoods")[0].GetProperty("qty").GetInt32().ShouldBe(2);
        var settlements = await manager.GetFromJsonAsync<JsonElement>("/v1/r/settlements", ct);
        settlements.GetArrayLength().ShouldBe(1);
        settlements[0].GetProperty("title").GetString()!.ShouldMatch("^[\u0600-\u06FF\u200C ]+$");
        settlements[0].GetProperty("cashReceivedByRestaurant").GetInt64().ShouldBe(150_000);
        var gross = settlements[0].GetProperty("grossTotal").GetInt64();
        // The delivery fee (20,000 toman) is outside the restaurant commission since KAN-74.
        var commission = (long)decimal.Floor((gross - 20_000) * 0.12m);
        settlements[0].GetProperty("commissionAmount").GetInt64().ShouldBe(commission);
        settlements[0].GetProperty("net").GetInt64().ShouldBe(gross - commission - 2_400 - 150_000); // 12% courier commission on the 20,000 fee
        var id = settlements[0].GetProperty("id").GetString();
        var path = $"/v1/r/settlements/{id}";
        var detail = await manager.GetFromJsonAsync<JsonElement>(path, ct);
        detail.GetProperty("id").GetString().ShouldBe(id);
        detail.GetProperty("net").GetInt64().ShouldBe(settlements[0].GetProperty("net").GetInt64());

        var debt = await manager.GetFromJsonAsync<JsonElement>("/v1/r/debt", ct);
        debt.GetProperty("outstanding").GetInt64().ShouldBe(Math.Max(0, -settlements[0].GetProperty("net").GetInt64()));
        debt.GetProperty("level").GetString().ShouldBe("ok");
        debt.GetProperty("cashDisabled").GetBoolean().ShouldBeFalse();
        debt.GetProperty("lastOffsets").GetArrayLength().ShouldBe(0);
        using var privateDebt = await customer.GetAsync("/v1/r/debt", ct);
        privateDebt.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var invoice = await manager.GetAsync($"{path}/invoice", ct);
        invoice.StatusCode.ShouldBe(HttpStatusCode.OK);
        invoice.Content.Headers.ContentType?.MediaType.ShouldBe("application/pdf");
        invoice.Content.Headers.ContentDisposition?.FileName.ShouldBe($"loghmechi-settlement-{id}.pdf");
        var pdf = await invoice.Content.ReadAsStringAsync(ct);
        pdf.ShouldStartWith("%PDF-1.4");
        pdf.ShouldContain("Loghme Chi courier fees");
        pdf.ShouldContain("Cash received by restaurant: 150,000 toman");

        using var forbidden = await customer.GetAsync(path, ct);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var (otherManager, _) = await new OrderingTestData(fx).Catalog.ManagerAsync(data.City, ct);
        using var other = otherManager;
        using var concealed = await other.GetAsync($"{path}/invoice", ct);
        concealed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
