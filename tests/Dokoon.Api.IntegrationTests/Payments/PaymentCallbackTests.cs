using System.Net;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Serilog.Events;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class PaymentCallbackTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly PaymentTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Verified_zibal_callback_redirects_and_places_the_paid_order_for_the_restaurant()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        _data.ScriptVerify(order.AmountToman * 10);
        using var browser = fx.Api.Client();

        using var callback = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId), Ct);

        _data.AssertRedirect(callback, "ok", order.Id);
        await PaymentTestData.EventuallyAsync(async ct =>
        {
            using var response = await order.Checkout.Manager.GetAsync("/v1/r/orders?tab=new", ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var items = (await OrderingTestData.JsonAsync(response, ct)).GetProperty("items");
            return items.EnumerateArray().Any(item => item.GetProperty("id").GetGuid() == order.Id);
        }, "The paid order did not appear in the restaurant's new orders", Ct);
        var detail = await PaymentTestData.ReadOrderAsync(order, Ct);
        detail.GetProperty("status").GetString().ShouldBe("PLACED");
        detail.GetProperty("paymentStatus").GetString().ShouldBe("paid");
    }

    [Fact]
    public async Task Reported_success_with_a_declined_verify_redirects_fail_and_keeps_order_pending()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        fx.GatewayHandler.Script(PaymentTestData.VerifyPath, """{"result":202}""");
        using var browser = fx.Api.Client();

        using var callback = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId), Ct);

        _data.AssertRedirect(callback, "fail", order.Id);
        await PaymentTestData.EventuallyAsync(async ct =>
            (await PaymentTestData.ReadOrderAsync(order, ct)).GetProperty("paymentStatus").GetString() == "failed",
            "The failed payment did not reach Ordering", Ct);
        var detail = await PaymentTestData.ReadOrderAsync(order, Ct);
        detail.GetProperty("status").GetString().ShouldBe("PENDING_PAYMENT");
        (await _data.PaymentSuccessesAsync(order.Id, Ct)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(1, false)]
    public async Task Reported_failure_for_a_paid_payment_uses_verify_and_its_amount(int status, bool amountMatches)
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        var amountRial = order.AmountToman * 10;
        fx.GatewayHandler.Script(PaymentTestData.InquiryPath, $$"""{"result":100,"status":{{status}},"amount":{{amountRial}}}""");
        _data.ScriptVerify(amountMatches ? amountRial : amountRial - 10);
        var before = fx.GatewayHandler.Calls.Count;
        using var browser = fx.Api.Client();

        using var callback = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId, success: false), Ct);
        using var duplicate = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId, success: false), Ct);

        var expectedResult = amountMatches ? "ok" : "fail";
        _data.AssertRedirect(callback, expectedResult, order.Id);
        _data.AssertRedirect(duplicate, expectedResult, order.Id);
        fx.GatewayHandler.Calls.Skip(before).Select(call => call.Path)
            .ShouldBe([PaymentTestData.InquiryPath, PaymentTestData.VerifyPath]);
        var attempt = await _data.ReadAttemptAsync(order, Ct);
        attempt.Status.ShouldBe(amountMatches ? PaymentStatus.Succeeded : PaymentStatus.Failed);
        if (amountMatches)
        {
            attempt.RefNumber.ShouldBe("test-ref");
            (await _data.PaymentSuccessesAsync(order.Id, Ct)).ShouldHaveSingleItem();
        }
        else
        {
            (await _data.PaymentSuccessesAsync(order.Id, Ct)).ShouldBeEmpty();
        }
    }

    [Theory]
    [InlineData("""{"result":100,"status":-1}""")]
    [InlineData("""{"result":100,"status":-2}""")]
    [InlineData("""{"result":100,"status":99}""")]
    [InlineData("""{"result":102}""")]
    public async Task Inconclusive_inquiry_leaves_the_attempt_open_for_a_later_verified_callback(string inquiry)
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        fx.GatewayHandler.Script(PaymentTestData.InquiryPath, inquiry);
        var before = fx.GatewayHandler.Calls.Count;
        using var browser = fx.Api.Client();

        using var callback = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId, success: false), Ct);

        _data.AssertRedirect(callback, "fail", order.Id);
        fx.GatewayHandler.Calls.Skip(before).Select(call => call.Path).ShouldBe([PaymentTestData.InquiryPath]);
        (await _data.ReadAttemptAsync(order, Ct)).Status.ShouldBe(PaymentStatus.Initiated);
        (await _data.PaymentFailuresAsync(order.Id, Ct)).ShouldBeEmpty();

        _data.ScriptVerify(order.AmountToman * 10);
        using var later = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId), Ct);

        _data.AssertRedirect(later, "ok", order.Id);
        (await _data.PaymentSuccessesAsync(order.Id, Ct)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Confirmed_cancellation_fails_the_attempt_once_without_verify()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        fx.GatewayHandler.Script(PaymentTestData.InquiryPath, """{"result":100,"status":3}""");
        var before = fx.GatewayHandler.Calls.Count;
        using var browser = fx.Api.Client();

        using var callback = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId, success: false), Ct);
        using var duplicate = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId, success: false), Ct);

        _data.AssertRedirect(callback, "fail", order.Id);
        _data.AssertRedirect(duplicate, "fail", order.Id);
        fx.GatewayHandler.Calls.Skip(before).Select(call => call.Path).ShouldBe([PaymentTestData.InquiryPath]);
        (await _data.ReadAttemptAsync(order, Ct)).Status.ShouldBe(PaymentStatus.Failed);
        (await _data.PaymentFailuresAsync(order.Id, Ct)).ShouldHaveSingleItem().ShouldContain("canceled_by_user");
    }

    [Fact]
    public async Task Wrong_verified_amount_redirects_fail_and_emits_one_payment_alert()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        _data.ScriptVerify(order.AmountToman * 10 - 10);
        var previousLogs = fx.Api.Logs.Events.Count;
        using var browser = fx.Api.Client();

        using var callback = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId), Ct);

        _data.AssertRedirect(callback, "fail", order.Id);
        var alert = fx.Api.Logs.Events.Skip(previousLogs).Where(entry => entry.Level == LogEventLevel.Warning
            && entry.Properties.TryGetValue("EventId", out var eventId)
            && eventId is StructureValue structure
            && structure.Properties.Any(property => property.Name == "Id" && property.Value is ScalarValue { Value: 9100 })
            && structure.Properties.Any(property => property.Name == "Name" && property.Value is ScalarValue { Value: "PaymentAlert" }))
            .ShouldHaveSingleItem();
        ($"{alert.RenderMessage()} {string.Join(" ", alert.Properties.Values)}").ShouldContain("verify_mismatch");
        (await _data.PaymentSuccessesAsync(order.Id, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Unknown_track_id_redirects_fail_without_an_order_id_or_verify()
    {
        var before = _data.VerifyCalls;
        using var browser = fx.Api.Client();

        using var callback = await browser.GetAsync(PaymentTestData.CallbackPath(PaymentTestData.NewTrackId()), Ct);

        _data.AssertRedirect(callback, "fail");
        _data.VerifyCalls.ShouldBe(before);
    }

    [Fact]
    public async Task Unknown_provider_redirects_fail_without_an_order_id_or_verify()
    {
        var before = _data.VerifyCalls;
        using var browser = fx.Api.Client();

        using var callback = await browser.GetAsync("/v1/payments/callback/unknown?success=1", Ct);

        _data.AssertRedirect(callback, "fail");
        _data.VerifyCalls.ShouldBe(before);
    }

    [Fact]
    public async Task Duplicate_callbacks_verify_once_and_publish_one_payment_succeeded()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        _data.ScriptVerify(order.AmountToman * 10);
        var before = _data.VerifyCalls;
        using var browser = fx.Api.Client();

        using var first = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId), Ct);
        using var second = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId), Ct);

        _data.AssertRedirect(first, "ok", order.Id);
        _data.AssertRedirect(second, "ok", order.Id);
        _data.VerifyCalls.ShouldBe(before + 1);
        (await _data.PaymentSuccessesAsync(order.Id, Ct)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Zibal_request_failure_falls_back_to_zarinpal()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        await _data.EnableAsync("zarinpal", 1, Ct);
        const string authority = "A00000000000000000000000000000418027";
        fx.GatewayHandler.Script(PaymentTestData.RequestPath, """{"result":102}""");
        fx.GatewayHandler.Script(PaymentTestData.ZarinpalRequestPath, $$$"""{"data":{"code":100,"authority":"{{{authority}}}"}}""");
        var before = fx.GatewayHandler.Calls.Count;
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);

        using var response = await OrderingTestData.PlaceAsync(checkout.Customer, checkout.Draft(payMethod: "online"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await OrderingTestData.JsonAsync(response, Ct);
        var order = created.GetProperty("order");
        order.GetProperty("status").GetString().ShouldBe("PENDING_PAYMENT");
        var payment = created.GetProperty("payment");
        var zarinpalBaseUrl = _data.Setting("Payments:Gateways:Zarinpal:BaseUrl", "https://payment.zarinpal.com");
        PaymentTestData.AssertPaymentInit(payment, "zarinpal", $"{zarinpalBaseUrl}/pg/StartPay/{authority}");
        var calls = fx.GatewayHandler.Calls.Skip(before).ToArray();
        calls.Select(call => call.Path).ShouldBe([PaymentTestData.RequestPath, PaymentTestData.ZarinpalRequestPath]);
        var amountRial = order.GetProperty("totals").GetProperty("total").GetInt64() * 10;
        using var zibal = JsonDocument.Parse(calls[0].Body);
        using var zarinpal = JsonDocument.Parse(calls[1].Body);
        zibal.RootElement.GetProperty("amount").GetInt64().ShouldBe(amountRial);
        zarinpal.RootElement.GetProperty("amount").GetInt64().ShouldBe(amountRial);
        zarinpal.RootElement.GetProperty("currency").GetString().ShouldBe("IRR");
    }
}

internal sealed record OnlineOrder(Guid Id, long AmountToman, long TrackId, DateTimeOffset Deadline, CheckoutFixture Checkout);

internal sealed class PaymentTestData(ApiStackFixture fx)
{
    internal const string RequestPath = "/v1/request";
    internal const string VerifyPath = "/v1/verify";
    internal const string InquiryPath = "/v1/inquiry";
    internal const string ZarinpalRequestPath = "/pg/v4/payment/request.json";
    private static long _trackId = 4_180_275_319;

    public int VerifyCalls => fx.GatewayHandler.Calls.Count(call => call.Path == VerifyPath);
    public static long NewTrackId() => Interlocked.Increment(ref _trackId);
    public string Setting(string key, string fallback) => fx.Api.Services.GetRequiredService<IConfiguration>()[key] ?? fallback;

    public async Task EnableAsync(string kind, int priority, CancellationToken ct)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        var settings = db.Set<PaymentGatewaySetting>();
        var now = TimeProvider.System.GetUtcNow();
        var setting = await settings.SingleOrDefaultAsync(item => item.Kind == kind, ct);
        if (setting is null)
        {
            var added = PaymentGatewaySetting.Add(kind, priority, now);
            added.IsSuccess.ShouldBeTrue();
            setting = added.Value;
            settings.Add(setting);
        }
        else
        {
            setting.SetPriority(priority).IsSuccess.ShouldBeTrue();
        }

        if (!setting.Enabled)
            setting.Enable(isConfigured: true, now).IsSuccess.ShouldBeTrue();

        await db.SaveChangesAsync(ct);
    }

    public async Task<OnlineOrder> PlaceZibalAsync(CancellationToken ct)
    {
        var trackId = NewTrackId();
        ScriptStart(trackId);
        var checkout = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var response = await OrderingTestData.PlaceAsync(checkout.Customer, checkout.Draft(payMethod: "online"), ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await OrderingTestData.JsonAsync(response, ct);
        var order = created.GetProperty("order");
        order.GetProperty("status").GetString().ShouldBe("PENDING_PAYMENT");
        order.GetProperty("paymentStatus").GetString().ShouldBe("pending");
        var deadline = AssertPaymentInit(created.GetProperty("payment"), "zibal", ZibalRedirect(trackId));
        deadline.ShouldBe(order.GetProperty("placedAt").GetDateTimeOffset().AddMinutes(15), TimeSpan.FromMilliseconds(1));
        return new OnlineOrder(order.GetProperty("id").GetGuid(), order.GetProperty("totals").GetProperty("total").GetInt64(),
            trackId, deadline, checkout);
    }

    public void ScriptStart(long trackId) => fx.GatewayHandler.Script(RequestPath, $$"""{"result":100,"trackId":{{trackId}}}""");

    public void ScriptVerify(long amountRial, TimeSpan? delay = null) =>
        fx.GatewayHandler.Script(VerifyPath, $$"""{"result":100,"amount":{{amountRial}},"refNumber":"test-ref","cardNumber":"123456******7890"}""",
            delay: delay);

    public static string CallbackPath(long trackId, bool success = true) =>
        FormattableString.Invariant($"/v1/payments/callback/zibal?trackId={trackId}&success={(success ? 1 : 0)}&orderId={Ids.New()}&status=2");

    public string ZibalRedirect(long trackId) =>
        FormattableString.Invariant($"{Setting("Payments:Gateways:Zibal:BaseUrl", "https://gateway.zibal.ir")}/start/{trackId}");

    public void AssertRedirect(HttpResponseMessage response, string result, Guid? orderId = null)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Found);
        var returnUrl = fx.Api.Services.GetRequiredService<IConfiguration>()["Payments:ReturnUrl"].ShouldNotBeNull();
        var query = orderId is null ? $"result={result}" : $"orderId={orderId}&result={result}";
        response.Headers.Location?.OriginalString.ShouldBe($"{returnUrl}?{query}");
    }

    public static DateTimeOffset AssertPaymentInit(JsonElement payment, string provider, string redirectUrl)
    {
        payment.EnumerateObject().Select(property => property.Name).ShouldBe(["provider", "redirectUrl", "expiresAt"], ignoreOrder: true);
        payment.GetProperty("provider").GetString().ShouldBe(provider);
        payment.GetProperty("redirectUrl").GetString().ShouldBe(redirectUrl);
        return payment.GetProperty("expiresAt").GetDateTimeOffset();
    }

    public static async Task<JsonElement> ReadOrderAsync(OnlineOrder order, CancellationToken ct)
    {
        using var response = await order.Checkout.Customer.GetAsync($"/v1/orders/{order.Id}", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await OrderingTestData.JsonAsync(response, ct);
    }

    public async Task<Payment> ReadAttemptAsync(OnlineOrder order, CancellationToken ct)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        var providerRef = order.TrackId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return await db.Set<Payment>().AsNoTracking()
            .SingleAsync(payment => payment.OrderId == order.Id && payment.ProviderRef == providerRef, ct);
    }

    public Task<string[]> PaymentSuccessesAsync(Guid orderId, CancellationToken ct) => PaymentOutboxAsync<PaymentSucceeded>(orderId, ct);

    public Task<string[]> PaymentFailuresAsync(Guid orderId, CancellationToken ct) => PaymentOutboxAsync<PaymentFailed>(orderId, ct);

    private async Task<string[]> PaymentOutboxAsync<T>(Guid orderId, CancellationToken ct) where T : IDomainEvent
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        return await OutboxAsync<T>(db, orderId, ct);
    }

    public async Task<string[]> OrderingOutboxAsync<T>(Guid orderId, CancellationToken ct) where T : IDomainEvent
    {
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        return await OutboxAsync<T>(db, orderId, ct);
    }

    private static async Task<string[]> OutboxAsync<T>(DbContext db, Guid orderId, CancellationToken ct) where T : IDomainEvent
    {
        var type = OutboxMessage.TypeNameOf(typeof(T));
        var payloads = await db.Set<OutboxMessage>().Where(outbox => outbox.Type == type).Select(outbox => outbox.Payload).ToListAsync(ct);
        return payloads.Where(payload => payload.Contains(orderId.ToString(), StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    public WebApplicationFactory<Program> WithClock(FakeTimeProvider clock, Action<IServiceCollection>? configure = null) =>
        fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            configure?.Invoke(services);
        }));

    public static async Task EventuallyAsync(Func<CancellationToken, Task<bool>> condition, string failure, CancellationToken ct)
    {
        var start = TimeProvider.System.GetTimestamp();
        while (TimeProvider.System.GetElapsedTime(start) < TimeSpan.FromSeconds(5))
        {
            if (await condition(ct))
                return;
            await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
        }

        throw new ShouldAssertException(failure);
    }
}
