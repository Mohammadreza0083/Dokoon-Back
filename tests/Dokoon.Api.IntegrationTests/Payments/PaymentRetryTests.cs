using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Ordering.Infrastructure;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class PaymentRetryTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly PaymentTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Owner_retries_and_receives_payment_init_with_original_deadline()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        await CancelAttemptAsync(order.Id, order.TrackId);
        var next = PaymentTestData.NewTrackId();
        _data.ScriptStart(next);

        using var retry = await RetryAsync(order.Checkout.Customer, order.Id);

        retry.StatusCode.ShouldBe(HttpStatusCode.OK);
        var payment = await OrderingTestData.JsonAsync(retry, Ct);
        PaymentTestData.AssertPaymentInit(payment, "zibal", _data.ZibalRedirect(next))
            .ShouldBe(order.Deadline, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Another_customer_gets_not_found_without_contacting_the_gateway()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        using var other = await fx.SignedInAsync();
        var calls = fx.GatewayHandler.Calls.Count;

        using var retry = await RetryAsync(other, order.Id);

        retry.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        fx.GatewayHandler.Calls.Count.ShouldBe(calls);
    }

    [Fact]
    public async Task Placed_order_returns_order_not_payable()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        _data.ScriptVerify(order.AmountToman * 10);
        using var browser = fx.Api.Client();
        using var callback = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId), Ct);
        _data.AssertRedirect(callback, "ok", order.Id);
        await PaymentTestData.EventuallyAsync(async ct =>
            (await PaymentTestData.ReadOrderAsync(order, ct)).GetProperty("status").GetString() == "PLACED",
            "Verified order did not reach PLACED", Ct);
        var calls = fx.GatewayHandler.Calls.Count;

        using var retry = await RetryAsync(order.Checkout.Customer, order.Id);

        await OrderingTestData.ErrorAsync(retry, HttpStatusCode.Conflict, "ORDER_NOT_PAYABLE", Ct);
        fx.GatewayHandler.Calls.Count.ShouldBe(calls);
    }

    [Fact]
    public async Task Sixth_attempt_returns_payment_attempts_exceeded()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var callsBefore = fx.GatewayHandler.Calls.Count;
        var order = await _data.PlaceZibalAsync(Ct);
        var trackId = order.TrackId;
        for (var attempt = 2; attempt <= 5; attempt++)
        {
            await CancelAttemptAsync(order.Id, trackId);
            trackId = PaymentTestData.NewTrackId();
            _data.ScriptStart(trackId);
            using var retry = await RetryAsync(order.Checkout.Customer, order.Id);
            retry.StatusCode.ShouldBe(HttpStatusCode.OK);
            PaymentTestData.AssertPaymentInit(await OrderingTestData.JsonAsync(retry, Ct), "zibal", _data.ZibalRedirect(trackId));
        }
        await CancelAttemptAsync(order.Id, trackId);

        using var sixth = await RetryAsync(order.Checkout.Customer, order.Id);

        await OrderingTestData.ErrorAsync(sixth, HttpStatusCode.Conflict, "PAYMENT_ATTEMPTS_EXCEEDED", Ct);
        fx.GatewayHandler.Calls.Skip(callsBefore).Select(call => call.Path)
            .ShouldBe(Enumerable.Repeat(new[] { PaymentTestData.RequestPath, PaymentTestData.InquiryPath }, 5)
                .SelectMany(paths => paths));
    }

    [Fact]
    public async Task Retry_after_payment_deadline_returns_order_not_payable()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        var clock = new FakeTimeProvider(order.Deadline.AddSeconds(1));
        await using var timedApi = _data.WithClock(clock, services =>
        {
            foreach (var registration in services.Where(service => service.ServiceType == typeof(IHostedService)
                && (service.ImplementationType == typeof(PaymentDeadlineExpirer)
                    || service.ImplementationFactory?.Method.ReturnType == typeof(PaymentDeadlineExpirer))).ToArray())
                services.Remove(registration);
        });
        using var customer = timedApi.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        // The original access token (15 minutes) has expired by the payment deadline, so sign in again
        // on the host whose clock is past the deadline; the order still belongs to the same customer.
        var phone = order.Checkout.Phone;
        (await customer.PostAsJsonAsync("/v1/auth/otp/request", new { phone }, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var verify = await customer.PostAsJsonAsync("/v1/auth/otp/verify", new { phone, code = ApiStackFixture.Code }, Ct);
        verify.StatusCode.ShouldBe(HttpStatusCode.OK);
        var token = (await verify.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("accessToken").GetString();
        customer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var calls = fx.GatewayHandler.Calls.Count;

        using var retry = await RetryAsync(customer, order.Id);

        await OrderingTestData.ErrorAsync(retry, HttpStatusCode.Conflict, "ORDER_NOT_PAYABLE", Ct);
        fx.GatewayHandler.Calls.Count.ShouldBe(calls);
    }

    private static async Task<HttpResponseMessage> RetryAsync(HttpClient client, Guid orderId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/orders/{orderId}/payment/retry");
        request.Headers.Add("Idempotency-Key", Ids.New().ToString());
        return await client.SendAsync(request, Ct);
    }

    private async Task CancelAttemptAsync(Guid orderId, long trackId)
    {
        fx.GatewayHandler.Script(PaymentTestData.InquiryPath, """{"result":100,"status":3}""");
        using var browser = fx.Api.Client();
        using var callback = await browser.GetAsync(PaymentTestData.CallbackPath(trackId, success: false), Ct);
        _data.AssertRedirect(callback, "fail", orderId);
    }
}
