using System.Net;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Promotions;

public sealed class PromoReservationConcurrencyTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Five_placements_against_a_discounted_quote_only_create_one_order()
    {
        var draft = await new OrderingTestData(fx).CheckoutAsync(Ct);
        await new PromotionTestData(fx).PromoAsync("RACE", Ct);
        (await QuotePromoTests.QuoteAsync(draft, "RACE")).GetProperty("promo").GetProperty("status").GetString().ShouldBe("ok");
        var replies = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => OrderingTestData.PlaceAsync(draft.Customer, draft.Draft(promoCode: "RACE"), Ct)));
        try
        {
            replies.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
            foreach (var failure in replies.Where(r => r.StatusCode != HttpStatusCode.Created))
            {
                await OrderingTestData.ErrorAsync(failure, HttpStatusCode.Conflict, "PRICE_CHANGED", Ct);
            }
        }
        finally
        {
            foreach (var reply in replies) reply.Dispose();
        }

        var freshQuote = await QuotePromoTests.QuoteAsync(draft, "RACE");
        freshQuote.GetProperty("promo").GetProperty("message").GetString().ShouldBe("PROMO_USER_LIMIT");
        using var undiscounted = await OrderingTestData.PlaceAsync(draft.Customer, draft.Draft(promoCode: "RACE"), Ct);
        undiscounted.StatusCode.ShouldBe(HttpStatusCode.Created);
        var order = (await OrderingTestData.JsonAsync(undiscounted, Ct)).GetProperty("order");
        order.GetProperty("totals").GetProperty("discount").GetInt64().ShouldBe(0);
    }

    [Theory]
    [InlineData("cash")]
    [InlineData("online")]
    public async Task Different_first_order_codes_can_only_discount_one_concurrent_placement(string payMethod)
    {
        if (payMethod == "online")
        {
            var payments = new PaymentTestData(fx);
            await payments.EnableAsync("zibal", 1, Ct);
            payments.ScriptStart(PaymentTestData.NewTrackId());
        }

        var draft = await new OrderingTestData(fx).CheckoutAsync(Ct);
        var codes = Enumerable.Range(0, 5).Select(i => $"FIRST-{payMethod.ToUpperInvariant()}-{i}").ToArray();
        foreach (var code in codes)
        {
            await new PromotionTestData(fx).PromoAsync(code, Ct, first: true);
            (await QuotePromoTests.QuoteAsync(draft, code)).GetProperty("promo").GetProperty("status").GetString().ShouldBe("ok");
        }

        var replies = await Task.WhenAll(codes.Select(code =>
            OrderingTestData.PlaceAsync(draft.Customer, draft.Draft(payMethod: payMethod, promoCode: code), Ct)));
        try
        {
            foreach (var reply in replies.Where(reply => reply.StatusCode != HttpStatusCode.Created))
            {
                await OrderingTestData.ErrorAsync(reply, HttpStatusCode.Conflict, "PRICE_CHANGED", Ct);
            }

            replies.Count(reply => reply.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        }
        finally
        {
            foreach (var reply in replies) reply.Dispose();
        }
    }

    [Fact]
    public async Task Ten_customers_competing_for_three_reservations_cannot_oversell()
    {
        await new PromotionTestData(fx).PromoAsync("CAP", Ct, total: 3);
        var work = Enumerable.Range(0, 10).Select(async _ =>
        {
            await using var scope = fx.Api.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IPromoReservations>()
                .ReserveAsync("CAP", Ids.New(), new PromoContext(Ids.New(), Ids.New(), Ids.New(), 100_000, false), Ct);
        });
        (await Task.WhenAll(work)).Count(result => result.IsSuccess).ShouldBe(3);
    }
}
