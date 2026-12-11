using System.Net;
using System.Net.Http.Json;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class PlaceOrderTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly OrderingTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Restaurant_detail_shows_a_600_second_accept_deadline()
    {
        var fixture = await _data.CheckoutAsync(Ct);
        using var placed = await OrderingTestData.PlaceAsync(fixture.Customer, fixture.Draft(), Ct);
        placed.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await OrderingTestData.JsonAsync(placed, Ct)).GetProperty("order").GetProperty("id").GetGuid();

        using var detail = await fixture.Manager.GetAsync($"/v1/r/orders/{id}", Ct);
        detail.StatusCode.ShouldBe(HttpStatusCode.OK);
        var order = await OrderingTestData.JsonAsync(detail, Ct);
        var placedAt = order.GetProperty("placedAt").GetDateTimeOffset();
        var acceptDeadline = order.GetProperty("acceptDeadline").GetDateTimeOffset();
        (acceptDeadline - placedAt).ShouldBe(TimeSpan.FromSeconds(600));
    }

    [Fact]
    public async Task Cash_placement_returns_created_and_replays_the_same_order_once()
    {
        var fixture = await _data.CheckoutAsync(Ct);
        var key = Ids.New().ToString();
        using var first = await OrderingTestData.PlaceAsync(fixture.Customer, fixture.Draft(), Ct, key);
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await OrderingTestData.JsonAsync(first, Ct);
        var order = body.GetProperty("order");
        var id = order.GetProperty("id").GetGuid();
        order.GetProperty("status").GetString().ShouldBe("PLACED");
        order.GetProperty("step").GetInt32().ShouldBe(0);
        order.GetProperty("paymentStatus").GetString().ShouldBe("cash_due");
        body.GetProperty("payment").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        first.Headers.Location!.OriginalString.ShouldBe($"/v1/orders/{id}");

        using var again = await OrderingTestData.PlaceAsync(fixture.Customer, fixture.Draft(), Ct, key);
        again.StatusCode.ShouldBe(HttpStatusCode.Created);
        again.Headers.GetValues("Idempotent-Replayed").ShouldBe(["true"]);
        (await OrderingTestData.JsonAsync(again, Ct)).GetProperty("order").GetProperty("id").GetGuid().ShouldBe(id);

        await using var db = OrderingDbContext.Create(fx.AppConnection);
        var restaurantId = fixture.Restaurant.Id;
        (await db.Database.SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM ordering.orders WHERE restaurant_id = {restaurantId}")
            .SingleAsync(Ct)).ShouldBe(1);
        (await db.Database.SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM ordering.order_events WHERE order_id = {id}")
            .SingleAsync(Ct)).ShouldBe(1);
        var eventType = OutboxMessage.TypeNameOf(typeof(OrderPlaced));
        var payloads = await db.Set<OutboxMessage>().Where(message => message.Type == eventType).Select(message => message.Payload).ToListAsync(Ct);
        payloads.Count(payload => payload.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
    }

    [Fact]
    public async Task Placing_requires_an_idempotency_key()
    {
        var fixture = await _data.CheckoutAsync(Ct);
        using var response = await fixture.Customer.PostAsJsonAsync(OrderingTestData.OrdersPath, fixture.Draft(), Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.BadRequest, "IDEMPOTENCY_KEY_REQUIRED", Ct);
    }

    [Theory]
    [InlineData("unavailable", HttpStatusCode.Conflict, "ITEM_UNAVAILABLE")]
    [InlineData("online", HttpStatusCode.UnprocessableEntity, "PAY_METHOD_UNAVAILABLE")]
    [InlineData("closed", HttpStatusCode.Conflict, "RESTAURANT_CLOSED")]
    public async Task Place_rejects_unavailable_cash_orders(string scenario, HttpStatusCode status, string code)
    {
        var fixture = await _data.CheckoutAsync(Ct, open: scenario != "closed");
        if (scenario == "unavailable")
            await _data.Catalog.UpdateFoodAsync(fixture.FoodId, f => f.SetAvailable(false, TimeProvider.System.GetUtcNow()), Ct);
        using var response = await OrderingTestData.PlaceAsync(fixture.Customer,
            fixture.Draft(payMethod: scenario == "online" ? "online" : "cash"), Ct);

        var error = await OrderingTestData.ErrorAsync(response, status, code, Ct);
        if (scenario == "unavailable")
            error.GetProperty("details").GetProperty("foodIds")[0].GetGuid().ShouldBe(fixture.FoodId);
    }

    [Fact]
    public async Task Price_change_after_quote_returns_the_current_price()
    {
        var fixture = await _data.CheckoutAsync(Ct);
        using var quote = await fixture.Customer.PostAsJsonAsync(OrderingTestData.QuotePath, fixture.Draft(), Ct);
        quote.StatusCode.ShouldBe(HttpStatusCode.OK);
        var old = (await OrderingTestData.JsonAsync(quote, Ct)).GetProperty("lines")[0].GetProperty("unitPrice").GetInt64();
        await ChangePriceAsync(fixture.FoodId);

        using var response = await OrderingTestData.PlaceAsync(fixture.Customer, fixture.Draft(clientPrice: old), Ct);

        var problem = await OrderingTestData.ErrorAsync(response, HttpStatusCode.Conflict, "PRICE_CHANGED", Ct);
        var line = problem.GetProperty("details").GetProperty("lines")[0];
        line.GetProperty("foodId").GetGuid().ShouldBe(fixture.FoodId);
        line.GetProperty("unitPrice").GetInt64().ShouldBe(120_000);
    }

    [Fact]
    public async Task Invalid_promo_places_with_the_same_undiscounted_total_seen_in_quote()
    {
        var fixture = await _data.CheckoutAsync(Ct);
        var draft = fixture.Draft(promoCode: "invalid-code");
        using var quote = await fixture.Customer.PostAsJsonAsync(OrderingTestData.QuotePath, draft, Ct);
        quote.StatusCode.ShouldBe(HttpStatusCode.OK);
        var pricing = await OrderingTestData.JsonAsync(quote, Ct);
        pricing.GetProperty("promo").GetProperty("message").GetString().ShouldBe("PROMO_INVALID");
        using var response = await OrderingTestData.PlaceAsync(fixture.Customer, draft, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var totals = (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("order").GetProperty("totals");

        totals.GetProperty("discount").GetInt64().ShouldBe(0);
        totals.GetProperty("total").GetInt64().ShouldBe(pricing.GetProperty("total").GetInt64());
    }

    [Fact]
    public async Task Concurrent_placements_get_distinct_numbers()
    {
        var fixture = await _data.CheckoutAsync(Ct);
        var numbers = await Task.WhenAll(PlaceAndReadNumberAsync(), PlaceAndReadNumberAsync());

        numbers.Distinct().Count().ShouldBe(2);
        numbers.ShouldAllBe(number => number >= 1001);

        async Task<long> PlaceAndReadNumberAsync()
        {
            using var response = await OrderingTestData.PlaceAsync(fixture.Customer, fixture.Draft(), Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.Created);
            var order = (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("order");
            return long.Parse(order.GetProperty("number").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    [Fact]
    public async Task Placed_order_keeps_its_price_and_address_after_catalog_and_address_edits()
    {
        var fixture = await _data.CheckoutAsync(Ct);
        using var response = await OrderingTestData.PlaceAsync(fixture.Customer, fixture.Draft(), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("order");
        var id = created.GetProperty("id").GetGuid();
        await ChangePriceAsync(fixture.FoodId);
        using var edited = await fixture.Customer.PatchAsJsonAsync($"/v1/addresses/{fixture.AddressId}",
            OrderingTestData.AddressBody(fixture.City.Center, "Changed street 2"), Ct);
        edited.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var detail = await fixture.Customer.GetAsync($"/v1/orders/{id}", Ct);
        detail.StatusCode.ShouldBe(HttpStatusCode.OK);
        var order = await OrderingTestData.JsonAsync(detail, Ct);
        order.GetProperty("address").GetProperty("fullText").GetString().ShouldBe(OrderingTestData.AddressText);
        order.GetProperty("lines")[0].GetProperty("unitPrice").GetInt64().ShouldBe(OrderingTestData.FoodPrice);
    }

    private Task ChangePriceAsync(Guid foodId) => _data.Catalog.UpdateFoodAsync(foodId, f =>
        f.Update(new FoodDetails(f.Name, "Tasty", 120_000, f.CategoryId, null, true), null, null,
            TimeProvider.System.GetUtcNow()).IsSuccess.ShouldBeTrue(), Ct);
}
