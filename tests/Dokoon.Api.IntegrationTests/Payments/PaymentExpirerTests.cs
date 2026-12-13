using System.Text.Json;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class PaymentExpirerTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly PaymentTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Missed_callback_is_recovered_by_paid_unverified_inquiry_and_verify()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        var attempt = await StartShortAttemptAsync(order);
        var amountRial = order.AmountToman * 10;
        fx.GatewayHandler.Script(PaymentTestData.InquiryPath, $$"""{"result":100,"status":2,"amount":{{amountRial}}}""");
        _data.ScriptVerify(amountRial);
        var previousCalls = fx.GatewayHandler.Calls.Count;
        var clock = new FakeTimeProvider(attempt.ExpiresAt.AddMinutes(2).AddSeconds(1));
        clock.GetUtcNow().ShouldBeLessThan(order.Deadline);
        await using var timedApi = _data.WithClock(clock);
        _ = timedApi.Services;

        await WaitForSweepAsync(clock, async ct =>
            (await PaymentTestData.ReadOrderAsync(order, ct)).GetProperty("status").GetString() == "PLACED",
            "Inquiry and verification did not place the order");

        fx.GatewayHandler.Calls.Skip(previousCalls).Select(call => call.Path)
            .ShouldBe([PaymentTestData.InquiryPath, PaymentTestData.VerifyPath]);
        var detail = await PaymentTestData.ReadOrderAsync(order, Ct);
        detail.GetProperty("paymentStatus").GetString().ShouldBe("paid");
        (await _data.PaymentSuccessesAsync(order.Id, Ct)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Failed_inquiry_expires_the_attempt_without_verify()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        var attempt = await StartShortAttemptAsync(order);
        fx.GatewayHandler.Script(PaymentTestData.InquiryPath, """{"result":100,"status":3,"amount":0}""");
        var previousCalls = fx.GatewayHandler.Calls.Count;
        var clock = new FakeTimeProvider(attempt.ExpiresAt.AddMinutes(2).AddSeconds(1));
        await using var timedApi = _data.WithClock(clock);
        _ = timedApi.Services;

        await WaitForSweepAsync(clock, async ct =>
        {
            await using var scope = fx.Api.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
            var status = await db.Set<Payment>().Where(item => item.Id == attempt.PaymentId).Select(item => item.Status).SingleAsync(ct);
            return status == PaymentStatus.Expired;
        }, "The failed inquiry did not expire the payment attempt");

        fx.GatewayHandler.Calls.Skip(previousCalls).Select(call => call.Path).ShouldBe([PaymentTestData.InquiryPath]);
        (await _data.PaymentSuccessesAsync(order.Id, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Verified_late_payment_emits_payment_succeeded_then_order_payment_orphaned()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        var clock = new FakeTimeProvider(order.Deadline.AddSeconds(1));
        await using var timedApi = _data.WithClock(clock);
        using var browser = timedApi.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        await WaitForSweepAsync(clock, async ct =>
            (await PaymentTestData.ReadOrderAsync(order, ct)).GetProperty("status").GetString() == "EXPIRED",
            "The order did not expire before the callback");
        _data.ScriptVerify(order.AmountToman * 10);

        using var callback = await browser.GetAsync(PaymentTestData.CallbackPath(order.TrackId), Ct);

        _data.AssertRedirect(callback, "ok", order.Id);
        var settled = (await _data.PaymentSuccessesAsync(order.Id, Ct)).ShouldHaveSingleItem();
        await PaymentTestData.EventuallyAsync(async ct =>
            (await _data.OrderingOutboxAsync<OrderPaymentOrphaned>(order.Id, ct)).Length == 1,
            "Ordering did not publish OrderPaymentOrphaned for the verified late payment", Ct);
        var orphaned = (await _data.OrderingOutboxAsync<OrderPaymentOrphaned>(order.Id, Ct)).ShouldHaveSingleItem();
        var success = JsonSerializer.Deserialize<PaymentSucceeded>(settled, JsonSerializerOptions.Web).ShouldNotBeNull();
        var orphan = JsonSerializer.Deserialize<OrderPaymentOrphaned>(orphaned, JsonSerializerOptions.Web).ShouldNotBeNull();
        orphan.OrderId.ShouldBe(order.Id);
        orphan.PaymentId.ShouldBe(success.PaymentId);
        orphan.AmountToman.ShouldBe(order.AmountToman);
        var detail = await PaymentTestData.ReadOrderAsync(order, Ct);
        detail.GetProperty("status").GetString().ShouldBe("EXPIRED");
        detail.GetProperty("paymentStatus").GetString().ShouldBe("pending");
    }

    private static Task WaitForSweepAsync(FakeTimeProvider clock, Func<CancellationToken, Task<bool>> condition, string failure)
    {
        var started = TimeProvider.System.GetTimestamp();
        var ticks = 0;
        return PaymentTestData.EventuallyAsync(async ct =>
        {
            if (ticks < 2 && TimeProvider.System.GetElapsedTime(started) >= TimeSpan.FromSeconds(ticks + 1))
            {
                clock.Advance(TimeSpan.FromSeconds(30));
                ticks++;
            }
            return await condition(ct);
        }, failure, Ct);
    }

    private async Task<PaymentStarted> StartShortAttemptAsync(OnlineOrder order)
    {
        // The attempt sweeps after its two-minute grace period. The order must still be payable then.
        _data.ScriptStart(PaymentTestData.NewTrackId());
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var initiator = scope.ServiceProvider.GetRequiredService<IPaymentInitiator>();
        var expiresAt = order.Deadline.AddMinutes(-14);
        var started = await initiator.StartAsync(new PaymentStartRequest(order.Id, order.Checkout.CustomerId,
            order.AmountToman, expiresAt, CustomerPhone: null), Ct);
        started.IsSuccess.ShouldBeTrue();
        started.Value.ExpiresAt.ShouldBe(expiresAt, TimeSpan.FromMilliseconds(1));
        return started.Value;
    }
}
