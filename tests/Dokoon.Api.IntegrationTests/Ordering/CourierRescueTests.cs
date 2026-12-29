using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Dispatch;
using Dokoon.Api.IntegrationTests.Onboarding;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class CourierRescueTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly OrderingTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rescue_changes_provider_masks_phone_and_keeps_customer_amount()
    {
        var (data, id) = await PlaceAsync();
        using var initial = await data.Manager.GetAsync($"/v1/r/orders/{id}", Ct);
        var before = await OrderingTestData.JsonAsync(initial, Ct);
        before.GetProperty("recipient").GetProperty("phoneFull").GetBoolean().ShouldBeTrue();
        before.GetProperty("allowedActions").EnumerateArray().Select(action => action.GetString()).ShouldContain("request_loghmechi_courier");

        var quote = await QuoteAsync(data.Manager, id);
        var quoteId = quote.GetProperty("quoteId").GetString();
        var customerBefore = await FulfillmentOrderTestData.CustomerDetailAsync(data.Customer, id, Ct);
        var key = Ids.New().ToString();
        using var confirmed = await ConfirmAsync(data.Manager, id, new { quoteId, acknowledged = true }, key);
        confirmed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var order = await OrderingTestData.JsonAsync(confirmed, Ct);
        order.GetProperty("deliveryProvider").GetString().ShouldBe("LOGHMECHI");
        order.GetProperty("providerChange").GetProperty("reason").GetString().ShouldBe("RESTAURANT_COURIER_UNAVAILABLE");
        order.GetProperty("recipient").GetProperty("phoneFull").GetBoolean().ShouldBeFalse();
        order.GetProperty("allowedActions").EnumerateArray().Select(action => action.GetString()).ShouldNotContain("request_loghmechi_courier");

        var customer = await FulfillmentOrderTestData.CustomerDetailAsync(data.Customer, id, Ct);
        customer.GetProperty("totals").GetRawText().ShouldBe(customerBefore.GetProperty("totals").GetRawText());
        customer.TryGetProperty("adjustments", out _).ShouldBeFalse();

        using var replay = await ConfirmAsync(data.Manager, id, new { quoteId, acknowledged = true }, key);
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var used = await ConfirmAsync(data.Manager, id, new { quoteId, acknowledged = true }, Ids.New().ToString());
        await OrderingTestData.ErrorAsync(used, HttpStatusCode.Conflict, "QUOTE_EXPIRED", Ct);
    }

    [Fact]
    public async Task Rescue_requires_owner_authentication_acknowledgment_and_idempotency()
    {
        var (data, id) = await PlaceAsync();
        var quote = await QuoteAsync(data.Manager, id);
        var quoteId = quote.GetProperty("quoteId").GetString();
        var body = new { quoteId, acknowledged = true };
        using var anonymous = fx.Api.Client();
        using var unauthenticated = await ConfirmAsync(anonymous, id, body, Ids.New().ToString());
        unauthenticated.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var forbidden = await ConfirmAsync(data.Customer, id, body, Ids.New().ToString());
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var (other, _) = await _data.Catalog.ManagerAsync(data.City, Ct);
        using var otherManager = other;
        using var hidden = await ConfirmAsync(otherManager, id, body, Ids.New().ToString());
        hidden.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var noKey = await ConfirmAsync(data.Manager, id, body, null);
        noKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var noAcknowledgment = await ConfirmAsync(data.Manager, id, new { quoteId }, Ids.New().ToString());
        noAcknowledgment.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var unknown = await ConfirmAsync(data.Manager, id, new { quoteId = Ids.New().ToString("N"), acknowledged = true }, Ids.New().ToString());
        await OrderingTestData.ErrorAsync(unknown, HttpStatusCode.Conflict, "QUOTE_EXPIRED", Ct);
    }

    [Fact]
    public async Task Expired_or_another_orders_quote_cannot_be_used()
    {
        var (data, id) = await PlaceAsync();
        var quoteId = Ids.New().ToString("N");
        using var scope = fx.Api.Services.CreateScope();
        var quotes = scope.ServiceProvider.GetRequiredService<ICourierRescueQuoteStore>();
        var expired = new CourierRescueQuoteDto(quoteId, 20_000, 30_000, 10_000, OnboardingTestData.PartnerTermsVersion,
            TimeProvider.System.GetUtcNow().AddMinutes(-1));
        (await quotes.IssueAsync(new CourierRescueQuote(id, data.Restaurant.Id, expired), Ct)).IsSuccess.ShouldBeTrue();
        using var denied = await ConfirmAsync(data.Manager, id, new { quoteId, acknowledged = true }, Ids.New().ToString());
        await OrderingTestData.ErrorAsync(denied, HttpStatusCode.Conflict, "QUOTE_EXPIRED", Ct);

        var otherId = Ids.New().ToString("N");
        var another = expired with { QuoteId = otherId, ExpiresAt = TimeProvider.System.GetUtcNow().AddMinutes(5) };
        (await quotes.IssueAsync(new CourierRescueQuote(Ids.New(), data.Restaurant.Id, another), Ct)).IsSuccess.ShouldBeTrue();
        using var foreign = await ConfirmAsync(data.Manager, id, new { quoteId = otherId, acknowledged = true }, Ids.New().ToString());
        await OrderingTestData.ErrorAsync(foreign, HttpStatusCode.Conflict, "QUOTE_EXPIRED", Ct);
    }

    [Fact]
    public async Task Ship_and_rescue_are_mutually_exclusive()
    {
        var (data, id) = await PlaceAsync();
        var quote = await QuoteAsync(data.Manager, id);
        var quoteId = quote.GetProperty("quoteId").GetString();
        using var ship = new HttpRequestMessage(HttpMethod.Post, $"/v1/r/orders/{id}/ship");
        ship.Headers.Add("Idempotency-Key", Ids.New().ToString());
        var responses = await Task.WhenAll(data.Manager.SendAsync(ship, Ct),
            ConfirmAsync(data.Manager, id, new { quoteId, acknowledged = true }, Ids.New().ToString()));
        using var shipped = responses[0];
        using var rescued = responses[1];
        responses.Count(response => response.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        responses.Count(response => response.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);
    }

    [Fact]
    public async Task Actions_offered_for_an_own_courier_order_work_on_routes_with_the_same_name()
    {
        var (data, id) = await PlaceAsync();
        using var ship = await PostWithKeyAsync(data.Manager, id, "ship");
        ship.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(ship, Ct)).GetProperty("allowedActions").EnumerateArray()
            .Select(action => action.GetString()).ShouldContain("deliver");
        using var delivered = await PostWithKeyAsync(data.Manager, id, "deliver");
        delivered.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(delivered, Ct)).GetProperty("allowedActions").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Deliver_completes_a_ready_pickup_order_as_offered()
    {
        var data = await _data.CheckoutAsync(Ct);
        var id = await FulfillmentOrderTestData.PlaceAndAcceptAsync(data, FulfillmentOrderTestData.Draft(data, "pickup"), Ct);
        using var early = await PostWithKeyAsync(data.Manager, id, "deliver");
        early.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        await FulfillmentOrderTestData.ActionAsync(data.Manager, id, "ready", null, Ct);
        using var delivered = await PostWithKeyAsync(data.Manager, id, "deliver");
        delivered.StatusCode.ShouldBe(HttpStatusCode.OK);
        var customer = await FulfillmentOrderTestData.CustomerDetailAsync(data.Customer, id, Ct);
        customer.GetProperty("status").GetString().ShouldBe("DELIVERED");
    }

    [Fact]
    public async Task Cancel_after_a_failed_rescue_refunds_everything_and_costs_the_restaurant_nothing()
    {
        const long difference = 10_000;
        await new OnboardingTestData(fx).PublishFixtureTermsAsync(Ct);
        var data = await _data.CheckoutAsync(Ct);
        var refunds = new RefundTestData(fx);
        var dispatch = new DispatchOfferTestData(fx);
        var (placed, payment) = await refunds.PaidOrderAsync(data, Ct);
        await dispatch.SetProviderAsync(placed.Id, "own");
        await FulfillmentOrderTestData.ActionAsync(data.Manager, placed.Id, "accept", new { prepMinutes = 20 }, Ct);
        var debtBefore = await (await data.Manager.GetAsync("/v1/r/debt", Ct)).Content.ReadAsStringAsync(Ct);

        var quoteId = Ids.New().ToString("N");
        using (var scope = fx.Api.Services.CreateScope())
        {
            var quote = new CourierRescueQuoteDto(quoteId, 20_000, 20_000 + difference, difference,
                OnboardingTestData.PartnerTermsVersion, TimeProvider.System.GetUtcNow().AddMinutes(5));
            (await scope.ServiceProvider.GetRequiredService<ICourierRescueQuoteStore>()
                .IssueAsync(new CourierRescueQuote(placed.Id, data.Restaurant.Id, quote), Ct)).IsSuccess.ShouldBeTrue();
        }

        using var rescued = await ConfirmAsync(data.Manager, placed.Id, new { quoteId, acknowledged = true }, Ids.New().ToString());
        rescued.StatusCode.ShouldBe(HttpStatusCode.OK);
        await DispatchOfferTestData.EventuallyAsync(async () => await dispatch.JobCountAsync(placed.Id) == 1);
        await FulfillmentOrderTestData.ActionAsync(data.Manager, placed.Id, "ready", null, Ct);
        await DispatchOfferTestData.EventuallyAsync(async () => await dispatch.WaveAsync(placed.Id) > 0);
        await dispatch.SetSearchExhaustedAsync(placed.Id);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/orders/{placed.Id}/no-courier-choice")
        {
            Content = JsonContent.Create(new { choice = "CANCEL" }),
        };
        request.Headers.Add("Idempotency-Key", Ids.New().ToString());
        using var canceled = await data.Customer.SendAsync(request, Ct);
        canceled.StatusCode.ShouldBe(HttpStatusCode.OK, await canceled.Content.ReadAsStringAsync(Ct));

        var refund = await refunds.WaitForManualRefundAsync(placed.Id, Ct);
        refund.PaymentId.ShouldBe(payment.Id);
        refund.AmountToman.ShouldBe(placed.ItemsTotal + placed.DeliveryFee);
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        var order = await db.Orders.AsNoTracking().SingleAsync(row => row.Id == placed.Id, Ct);
        order.Status.ShouldBe(OrderStatus.CanceledByCustomer);
        order.RejectReasonId.ShouldBeNull();
        order.CourierRescueDiff.ShouldBe(0);
        var debtAfter = await (await data.Manager.GetAsync("/v1/r/debt", Ct)).Content.ReadAsStringAsync(Ct);
        debtAfter.ShouldBe(debtBefore);
    }

    private static async Task<HttpResponseMessage> PostWithKeyAsync(HttpClient manager, Guid id, string action)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/r/orders/{id}/{action}");
        request.Headers.Add("Idempotency-Key", Ids.New().ToString());
        return await manager.SendAsync(request, Ct);
    }

    private async Task<(CheckoutFixture Data, Guid Id)> PlaceAsync()
    {
        await new OnboardingTestData(fx).PublishFixtureTermsAsync(Ct);
        var data = await _data.CheckoutAsync(Ct);
        await FulfillmentOrderTestData.UseOwnCourierAsync(data.Manager, Ct);
        var id = await FulfillmentOrderTestData.PlaceAndAcceptAsync(data,
            FulfillmentOrderTestData.Draft(data, "delivery", data.AddressId), Ct);
        return (data, id);
    }

    private static async Task<JsonElement> QuoteAsync(HttpClient manager, Guid id)
    {
        using var response = await manager.PostAsync($"/v1/r/orders/{id}/loghmechi-courier/quote", null, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await OrderingTestData.JsonAsync(response, Ct);
    }

    private static async Task<HttpResponseMessage> ConfirmAsync(HttpClient client, Guid id, object body, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/r/orders/{id}/loghmechi-courier")
        {
            Content = JsonContent.Create(body),
        };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request, Ct);
    }
}
