using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.SharedKernel;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class PickupOrderTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly OrderingTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pickup_quote_without_address_has_zero_delivery_fee_and_allows_cash()
    {
        var data = await _data.CheckoutAsync(Ct);
        await _data.Catalog.UpdateAsync(data.Restaurant.Id,
            restaurant => restaurant.UpdateSettings(false, true, 30, 45).IsSuccess.ShouldBeTrue(), Ct);

        using var response = await data.Customer.PostAsJsonAsync(OrderingTestData.QuotePath,
            FulfillmentOrderTestData.Draft(data, "pickup"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var quote = await OrderingTestData.JsonAsync(response, Ct);
        quote.GetProperty("deliveryFee").GetInt64().ShouldBe(0L);
        quote.GetProperty("total").GetInt64().ShouldBe(OrderingTestData.FoodPrice);
        quote.GetProperty("payMethods").EnumerateArray().Select(method => method.GetString()).ShouldContain("cash");
    }

    [Fact]
    public async Task Pickup_quote_ignores_an_address_outside_the_delivery_zone()
    {
        var data = await _data.CheckoutAsync(Ct);
        var city = data.City;
        await _data.Catalog.UpdateAsync(data.Restaurant.Id, restaurant =>
            restaurant.UpdateProfile(restaurant.Name, restaurant.AddressText, city.At(0.005, 0.05), city.CityId)
                .IsSuccess.ShouldBeTrue(), Ct);
        var address = await OrderingTestData.AddressAsync(data.Customer, (city.SouthLat + 0.095, city.Center.Lng), Ct);
        using var delivery = await data.Customer.PostAsJsonAsync(OrderingTestData.QuotePath,
            FulfillmentOrderTestData.Draft(data, "delivery", address), Ct);
        await OrderingTestData.ErrorAsync(delivery, HttpStatusCode.UnprocessableEntity, "OUT_OF_ZONE", Ct);

        using var pickup = await data.Customer.PostAsJsonAsync(OrderingTestData.QuotePath,
            FulfillmentOrderTestData.Draft(data, "pickup", address), Ct);

        pickup.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(pickup, Ct)).GetProperty("deliveryFee").GetInt64().ShouldBe(0L);
    }

    [Fact]
    public async Task Pickup_ready_notifies_the_customer_and_handover_delivers()
    {
        var data = await _data.CheckoutAsync(Ct);
        var id = await FulfillmentOrderTestData.PlaceAndAcceptAsync(data, FulfillmentOrderTestData.Draft(data, "pickup"), Ct);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var streamResponse = await data.Customer.GetAsync($"/v1/orders/{id}/events",
            HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        streamResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        streamResponse.Content.Headers.ContentType!.MediaType.ShouldBe("text/event-stream");
        using var reader = new StreamReader(await streamResponse.Content.ReadAsStreamAsync(deadline.Token));
        await ReadEventForStatusAsync(reader, "PREPARING", deadline.Token);

        await FulfillmentOrderTestData.ActionAsync(data.Manager, id, "ready", null, Ct);
        (await ReadEventForStatusAsync(reader, "READY", deadline.Token)).ShouldBe("order.updated");

        await FulfillmentOrderTestData.ActionAsync(data.Manager, id, "handover", new { }, Ct);
        var delivered = await FulfillmentOrderTestData.CustomerDetailAsync(data.Customer, id, Ct);
        delivered.GetProperty("status").GetString().ShouldBe("DELIVERED");
        delivered.GetProperty("step").GetInt32().ShouldBe(4);
        delivered.GetProperty("paymentStatus").GetString().ShouldBe("cash_collected");
        delivered.GetProperty("fulfillment").GetString().ShouldBe("pickup");
        delivered.GetProperty("courierMode").ValueKind.ShouldBe(JsonValueKind.Null);
        delivered.GetProperty("address").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Ready_with_own_courier_on_pickup_returns_bad_request()
    {
        var data = await _data.CheckoutAsync(Ct);
        var id = await FulfillmentOrderTestData.PlaceAndAcceptAsync(data, FulfillmentOrderTestData.Draft(data, "pickup"), Ct);

        using var response = await data.Manager.PostAsJsonAsync($"/v1/r/orders/{id}/ready", new { courier = "own" }, Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.BadRequest, "BAD_REQUEST", Ct);
        var order = await FulfillmentOrderTestData.CustomerDetailAsync(data.Customer, id, Ct);
        order.GetProperty("status").GetString().ShouldBe("PREPARING");
    }

    [Fact]
    public async Task Delivered_on_pickup_returns_order_state_conflict()
    {
        var data = await _data.CheckoutAsync(Ct);
        var id = await FulfillmentOrderTestData.PlaceAndAcceptAsync(data, FulfillmentOrderTestData.Draft(data, "pickup"), Ct);
        await FulfillmentOrderTestData.ActionAsync(data.Manager, id, "ready", null, Ct);

        using var response = await FulfillmentOrderTestData.DeliverAsync(data.Manager, id, new { }, Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.Conflict, "ORDER_STATE_CONFLICT", Ct);
        var order = await FulfillmentOrderTestData.CustomerDetailAsync(data.Customer, id, Ct);
        order.GetProperty("status").GetString().ShouldBe("READY");
    }

    private static async Task<string?> ReadEventForStatusAsync(StreamReader reader, string status, CancellationToken ct)
    {
        string? eventName = null;
        var data = new List<string>();
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (line.Length == 0)
            {
                if (data.Count > 0)
                {
                    using var frame = JsonDocument.Parse(string.Join('\n', data));
                    if (frame.RootElement.TryGetProperty("status", out var value) && value.GetString() == status)
                        return eventName;
                }

                eventName = null;
                data.Clear();
            }
            else if (line.StartsWith("event:", StringComparison.Ordinal))
            {
                eventName = line["event:".Length..].TrimStart(' ');
            }
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                data.Add(line["data:".Length..].TrimStart(' '));
            }
        }

        throw new InvalidOperationException($"The customer stream ended before sending {status}.");
    }
}

internal static class FulfillmentOrderTestData
{
    internal static object Draft(CheckoutFixture data, string fulfillment, Guid? address = null)
    {
        var draft = new Dictionary<string, object>
        {
            ["restaurantId"] = data.Restaurant.Id,
            ["fulfillment"] = fulfillment,
            ["lines"] = new[] { new { foodId = data.FoodId, qty = 1, optionIds = Array.Empty<Guid>() } },
            ["payMethod"] = "cash",
        };
        if (address.HasValue)
            draft["addressId"] = address.Value;

        return draft;
    }

    internal static async Task<Guid> PlaceAndAcceptAsync(CheckoutFixture data, object draft, CancellationToken ct)
    {
        using var placed = await OrderingTestData.PlaceAsync(data.Customer, draft, ct);
        placed.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await OrderingTestData.JsonAsync(placed, ct)).GetProperty("order").GetProperty("id").GetGuid();
        await ActionAsync(data.Manager, id, "accept", new { prepMinutes = 20 }, ct);
        return id;
    }

    internal static async Task<JsonElement> ActionAsync(HttpClient manager, Guid id, string action, object? body, CancellationToken ct)
    {
        var url = $"/v1/r/orders/{id}/{action}";
        using var response = body is null ? await manager.PostAsync(url, null, ct) : await manager.PostAsJsonAsync(url, body, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await OrderingTestData.JsonAsync(response, ct);
    }

    internal static async Task<HttpResponseMessage> DeliverAsync(HttpClient manager, Guid id, object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/r/orders/{id}/delivered")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("Idempotency-Key", Ids.New().ToString());
        return await manager.SendAsync(request, ct);
    }

    internal static async Task<JsonElement> CustomerDetailAsync(HttpClient customer, Guid id, CancellationToken ct)
    {
        using var response = await customer.GetAsync($"/v1/orders/{id}", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await OrderingTestData.JsonAsync(response, ct);
    }
}
