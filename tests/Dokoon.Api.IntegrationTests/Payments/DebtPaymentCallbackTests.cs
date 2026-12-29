using System.Globalization;
using System.Net;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class DebtPaymentCallbackTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Debt_attempt_budget_is_shared_by_managers_of_the_same_restaurant()
    {
        var data = new PaymentTestData(fx);
        await data.EnableAsync("zibal", 0, Ct);
        var restaurant = Ids.New();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            data.ScriptStart(PaymentTestData.NewTrackId());
            await using var scope = fx.Api.Services.CreateAsyncScope();
            var initiator = scope.ServiceProvider.GetRequiredService<IDebtPaymentInitiator>();
            (await initiator.StartAsync(new(restaurant, Ids.New(), 100_000, "restaurant-web"), Ct))
                .IsSuccess.ShouldBeTrue();
        }

        await using var nextScope = fx.Api.Services.CreateAsyncScope();
        var next = nextScope.ServiceProvider.GetRequiredService<IDebtPaymentInitiator>();
        var exceeded = await next.StartAsync(new(restaurant, Ids.New(), 100_000, "restaurant-web"), Ct);
        exceeded.Error.ShouldBe(PaymentErrors.PaymentAttemptsExceeded);
        data.ScriptStart(PaymentTestData.NewTrackId());
        (await next.StartAsync(new(Ids.New(), Ids.New(), 100_000, "restaurant-web"), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("restaurant-web", "https://panel.loghmechiapp.ir/reports", "ok")]
    [InlineData("restaurant-web", "https://panel.loghmechiapp.ir/reports", "fail")]
    [InlineData("restaurant-web", "https://panel.loghmechiapp.ir/reports", "cancel")]
    [InlineData("restaurant-android", "ir.loghmechiapp.restaurant://reports", "ok")]
    [InlineData("restaurant-android", "ir.loghmechiapp.restaurant://reports", "fail")]
    [InlineData("restaurant-android", "ir.loghmechiapp.restaurant://reports", "cancel")]
    public async Task Debt_callback_uses_saved_app_and_verified_amount(string app, string url, string outcome)
    {
        var data = new PaymentTestData(fx);
        await data.EnableAsync("zibal", 0, Ct);
        var track = PaymentTestData.NewTrackId();
        var restaurantId = Ids.New();
        const long amount = 100_000;
        data.ScriptStart(track);

        Guid paymentId;
        await using (var scope = fx.Api.Services.CreateAsyncScope())
        {
            var initiator = scope.ServiceProvider.GetRequiredService<IDebtPaymentInitiator>();
            var result = await initiator.StartAsync(new(restaurantId, Ids.New(), amount, app), Ct);
            result.IsSuccess.ShouldBeTrue();
            paymentId = result.Value.PaymentId;
        }

        if (outcome == "cancel")
        {
            fx.GatewayHandler.Script(PaymentTestData.InquiryPath, """{"result":100,"status":3}""");
        }
        else
        {
            data.ScriptVerify(outcome == "ok" ? amount * 10 : amount * 10 - 1);
        }

        using var browser = fx.Api.Client();
        using var callback = await browser.GetAsync(PaymentTestData.CallbackPath(track, success: outcome != "cancel"), Ct);
        callback.StatusCode.ShouldBe(HttpStatusCode.Found);
        callback.Headers.Location?.OriginalString.ShouldBe($"{url}?debtPay={outcome}");

        await using var readScope = fx.Api.Services.CreateAsyncScope();
        var db = readScope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        var payment = await db.Set<Payment>().AsNoTracking().SingleAsync(row => row.Id == paymentId, Ct);
        payment.OrderId.ShouldBeNull();
        payment.RestaurantId.ShouldBe(restaurantId);
        payment.ProviderRef.ShouldBe(track.ToString(CultureInfo.InvariantCulture));
        payment.Status.ShouldBe(outcome == "ok" ? PaymentStatus.Succeeded : PaymentStatus.Failed);
    }
}
