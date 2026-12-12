using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Catalog.Domain.Menu;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class OwnCourierOrderTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly OrderingTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Own_courier_handover_and_restaurant_delivery_collect_cash()
    {
        var data = await _data.CheckoutAsync(Ct);
        await _data.Catalog.UpdateFoodAsync(data.FoodId, food =>
            food.Update(new FoodDetails(food.Name, "Tasty", 32_000L, food.CategoryId, null, true), null, null,
                TimeProvider.System.GetUtcNow()).IsSuccess.ShouldBeTrue(), Ct);
        var id = await PlaceAndAcceptAsync(data);

        await FulfillmentOrderTestData.ActionAsync(data.Manager, id, "ready", new { courier = "own" }, Ct);
        using var detail = await data.Manager.GetAsync($"/v1/r/orders/{id}", Ct);
        detail.StatusCode.ShouldBe(HttpStatusCode.OK);
        var ready = await OrderingTestData.JsonAsync(detail, Ct);
        ready.GetProperty("fulfillment").GetString().ShouldBe("delivery");
        ready.GetProperty("courierMode").GetString().ShouldBe("own");
        var courier = ready.GetProperty("courier");
        courier.GetProperty("name").ValueKind.ShouldBe(JsonValueKind.Null);
        courier.GetProperty("statusText").GetString().ShouldBe("own");
        courier.GetProperty("canCall").GetBoolean().ShouldBeFalse();

        await FulfillmentOrderTestData.ActionAsync(data.Manager, id, "handover", new { }, Ct);
        var onTheWay = await FulfillmentOrderTestData.CustomerDetailAsync(data.Customer, id, Ct);
        onTheWay.GetProperty("status").GetString().ShouldBe("ON_THE_WAY");
        onTheWay.GetProperty("courierMode").GetString().ShouldBe("own");
        onTheWay.GetProperty("paymentStatus").GetString().ShouldBe("cash_due");
        onTheWay.GetProperty("totals").GetProperty("total").GetInt64().ShouldBe(52_000L);

        using var response = await FulfillmentOrderTestData.DeliverAsync(data.Manager, id, new { cashCollected = 52_000 }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("id").GetGuid().ShouldBe(id);
        var delivered = await FulfillmentOrderTestData.CustomerDetailAsync(data.Customer, id, Ct);
        delivered.GetProperty("status").GetString().ShouldBe("DELIVERED");
        delivered.GetProperty("step").GetInt32().ShouldBe(4);
        delivered.GetProperty("paymentStatus").GetString().ShouldBe("cash_collected");
    }

    [Fact]
    public async Task Delivered_conceals_an_order_from_another_restaurant()
    {
        var data = await _data.CheckoutAsync(Ct);
        var id = await PlaceAndAcceptAsync(data);
        await FulfillmentOrderTestData.ActionAsync(data.Manager, id, "ready", new { courier = "own" }, Ct);
        await FulfillmentOrderTestData.ActionAsync(data.Manager, id, "handover", new { }, Ct);
        var (otherManager, _) = await _data.Catalog.ManagerAsync(data.City, Ct);
        using var other = otherManager;

        using var response = await FulfillmentOrderTestData.DeliverAsync(other, id, new { cashCollected = 120_000 }, Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.NotFound, "NOT_FOUND", Ct);
        var unchanged = await FulfillmentOrderTestData.CustomerDetailAsync(data.Customer, id, Ct);
        unchanged.GetProperty("status").GetString().ShouldBe("ON_THE_WAY");

        using var owner = await FulfillmentOrderTestData.DeliverAsync(data.Manager, id, new { cashCollected = 120_000 }, Ct);
        owner.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Ready_without_a_body_uses_the_restaurants_own_courier_default()
    {
        var data = await _data.CheckoutAsync(Ct);
        using var settings = await data.Manager.PutAsJsonAsync("/v1/r/settings",
            new { allowCash = true, allowExtras = true, etaMin = 30, etaMax = 45, defaultCourier = "own" }, Ct);
        settings.StatusCode.ShouldBe(HttpStatusCode.OK);
        var id = await PlaceAndAcceptAsync(data);

        var ready = await FulfillmentOrderTestData.ActionAsync(data.Manager, id, "ready", null, Ct);

        ready.GetProperty("courierMode").GetString().ShouldBe("own");
        var customer = await FulfillmentOrderTestData.CustomerDetailAsync(data.Customer, id, Ct);
        customer.GetProperty("status").GetString().ShouldBe("READY");
        customer.GetProperty("courierMode").GetString().ShouldBe("own");
    }

    [Fact]
    public async Task Ready_with_an_unknown_courier_mode_returns_validation_failed()
    {
        var data = await _data.CheckoutAsync(Ct);
        var id = await PlaceAndAcceptAsync(data);

        using var response = await data.Manager.PostAsJsonAsync($"/v1/r/orders/{id}/ready", new { courier = "x" }, Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED", Ct);
        var order = await FulfillmentOrderTestData.CustomerDetailAsync(data.Customer, id, Ct);
        order.GetProperty("status").GetString().ShouldBe("PREPARING");
    }

    private static Task<Guid> PlaceAndAcceptAsync(CheckoutFixture data)
        => FulfillmentOrderTestData.PlaceAndAcceptAsync(data, FulfillmentOrderTestData.Draft(data, "delivery", data.AddressId), Ct);
}
