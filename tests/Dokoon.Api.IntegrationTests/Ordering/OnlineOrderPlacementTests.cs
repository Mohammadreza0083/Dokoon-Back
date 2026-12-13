using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class OnlineOrderPlacementTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task With_no_active_gateway_quote_excludes_online_and_placement_is_unavailable()
    {
        await using var db = PaymentsDbContext.Create(fx.AppConnection);
        await db.GatewaySettings.ExecuteDeleteAsync(Ct);
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        var draft = checkout.Draft(payMethod: "online");
        using var quote = await checkout.Customer.PostAsJsonAsync(OrderingTestData.QuotePath, draft, Ct);
        quote.StatusCode.ShouldBe(HttpStatusCode.OK);
        var methods = (await OrderingTestData.JsonAsync(quote, Ct)).GetProperty("payMethods");
        methods.EnumerateArray().Select(method => method.GetString()).ShouldNotContain("online");

        using var placed = await OrderingTestData.PlaceAsync(checkout.Customer, draft, Ct);
        await OrderingTestData.ErrorAsync(placed, HttpStatusCode.UnprocessableEntity, "PAY_METHOD_UNAVAILABLE", Ct);
    }

    [Fact]
    public async Task A_configured_enabled_gateway_offers_online_and_a_pending_order_stays_hidden_from_the_restaurant()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        var initiator = Substitute.For<IPaymentInitiator>();
        await using var api = await ConfiguredPaymentApiAsync(initiator, succeeds: true);
        using var customer = PaymentCustomer(api, checkout);
        var draft = checkout.Draft(payMethod: "online");
        using var quote = await customer.PostAsJsonAsync(OrderingTestData.QuotePath, draft, Ct);
        quote.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(quote, Ct)).GetProperty("payMethods")
            .EnumerateArray().Select(method => method.GetString()).ShouldContain("online");

        using var placed = await OrderingTestData.PlaceAsync(customer, draft, Ct);

        placed.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await OrderingTestData.JsonAsync(placed, Ct);
        var order = body.GetProperty("order");
        var id = order.GetProperty("id").GetGuid();
        order.GetProperty("status").GetString().ShouldBe("PENDING_PAYMENT");
        order.GetProperty("paymentStatus").GetString().ShouldBe("pending");
        order.GetProperty("payMethod").GetString().ShouldBe("online");
        order.GetProperty("step").GetInt32().ShouldBe(0);
        var payment = body.GetProperty("payment");
        payment.GetProperty("provider").GetString().ShouldBe("zibal");
        payment.GetProperty("redirectUrl").GetString().ShouldBe(CheckoutRedirectUrl);
        payment.GetProperty("expiresAt").GetDateTimeOffset().ShouldBe(order.GetProperty("placedAt").GetDateTimeOffset().AddMinutes(15));
        await initiator.Received(1).StartAsync(Arg.Is<PaymentStartRequest>(request =>
            request.OrderId == id && request.CustomerUserId == checkout.CustomerId
            && request.AmountToman == order.GetProperty("totals").GetProperty("total").GetInt64()), Arg.Any<CancellationToken>());

        using var restaurant = await checkout.Manager.GetAsync("/v1/r/orders?tab=new", Ct);
        restaurant.StatusCode.ShouldBe(HttpStatusCode.OK);
        var items = (await OrderingTestData.JsonAsync(restaurant, Ct)).GetProperty("items");
        items.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ShouldNotContain(id);
        using var detail = await checkout.Manager.GetAsync($"/v1/r/orders/{id}", Ct);
        detail.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_failed_payment_start_returns_created_with_null_payment()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        var initiator = Substitute.For<IPaymentInitiator>();
        await using var api = await ConfiguredPaymentApiAsync(initiator, succeeds: false);
        using var customer = PaymentCustomer(api, checkout);

        using var placed = await OrderingTestData.PlaceAsync(customer, checkout.Draft(payMethod: "online"), Ct);

        placed.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await OrderingTestData.JsonAsync(placed, Ct);
        body.GetProperty("payment").ValueKind.ShouldBe(JsonValueKind.Null);
        body.GetProperty("order").GetProperty("status").GetString().ShouldBe("PENDING_PAYMENT");
        await initiator.Received(1).StartAsync(Arg.Any<PaymentStartRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reusing_the_idempotency_key_replays_the_response_and_starts_payment_once()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        var initiator = Substitute.For<IPaymentInitiator>();
        await using var api = await ConfiguredPaymentApiAsync(initiator, succeeds: true);
        using var customer = PaymentCustomer(api, checkout);
        var key = Ids.New().ToString();
        var draft = checkout.Draft(payMethod: "online");

        using var first = await OrderingTestData.PlaceAsync(customer, draft, Ct, key);
        using var replay = await OrderingTestData.PlaceAsync(customer, draft, Ct, key);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        replay.Headers.GetValues("Idempotent-Replayed").ShouldBe(["true"]);
        (await replay.Content.ReadAsStringAsync(Ct)).ShouldBe(await first.Content.ReadAsStringAsync(Ct));
        await initiator.Received(1).StartAsync(Arg.Any<PaymentStartRequest>(), Arg.Any<CancellationToken>());
    }

    private const string CheckoutRedirectUrl = "https://gateway.example.test/start/test";

    private async Task<StackApiFactory> ConfiguredPaymentApiAsync(IPaymentInitiator initiator, bool succeeds)
    {
        var now = TimeProvider.System.GetUtcNow();
        await using var db = PaymentsDbContext.Create(fx.AppConnection);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO payments.gateway_settings (id, kind, enabled, priority, created_at, updated_at)
            VALUES ({Ids.New()}, 'zibal', true, 10, {now}, {now})
            ON CONFLICT (kind) DO UPDATE SET enabled = true
            """, Ct);

        var paymentId = Ids.New();
        initiator.StartAsync(Arg.Any<PaymentStartRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<Result<PaymentStarted>>(succeeds
                ? new PaymentStarted(paymentId, "zibal", CheckoutRedirectUrl, call.Arg<PaymentStartRequest>().ExpiresAt)
                : PaymentErrors.PaymentUnavailable));

        return fx.CreatePaymentApi(new Dictionary<string, string?>
        {
            ["Payments:Gateways:Zibal:Merchant"] = $"fixture-{Ids.New():N}",
        }, services => services.Replace(ServiceDescriptor.Scoped<IPaymentInitiator>(_ => initiator)));
    }

    private static HttpClient PaymentCustomer(StackApiFactory api, CheckoutFixture checkout)
    {
        var customer = api.Client();
        customer.DefaultRequestHeaders.Authorization = checkout.Customer.DefaultRequestHeaders.Authorization;
        return customer;
    }
}
