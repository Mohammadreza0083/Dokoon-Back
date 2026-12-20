using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Promotions;

public sealed class QuotePromoTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Welcome_discount_applies_to_items_only_and_is_first_order_only()
    {
        var draft = await new OrderingTestData(fx).CheckoutAsync(Ct);
        await new PromotionTestData(fx).PromoAsync("WELCOME", Ct, "percent", 20, 50_000, first: true);
        var body = await QuoteAsync(draft, " welcome ");
        body.GetProperty("promo").GetProperty("status").GetString().ShouldBe("ok");
        body.GetProperty("discount").GetInt64().ShouldBe(40_000);
        body.GetProperty("total").GetInt64().ShouldBe(180_000);

        using var placed = await OrderingTestData.PlaceAsync(draft.Customer, draft.Draft(), Ct);
        placed.StatusCode.ShouldBe(HttpStatusCode.Created);
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        await db.Orders.Where(o => o.CustomerUserId == draft.CustomerId)
            .ExecuteUpdateAsync(row => row.SetProperty(o => o.Status, OrderStatus.Delivered), Ct);
        AssertError(await QuoteAsync(draft, "WELCOME"), "PROMO_FIRST_ORDER_ONLY");
    }

    [Fact]
    public async Task Unknown_and_out_of_scope_codes_are_non_blocking_and_unknown_attempts_are_capped()
    {
        var draft = await new OrderingTestData(fx).CheckoutAsync(Ct);
        var data = new PromotionTestData(fx);
        await data.PromoAsync("FIX30", Ct);
        await data.PromoAsync("REST1", Ct, restaurants: [Ids.New()]);
        AssertError(await QuoteAsync(draft, "REST1"), "PROMO_NOT_APPLICABLE");
        for (var i = 0; i < 10; i++)
        {
            (await QuoteAsync(draft, "FIX30")).GetProperty("promo").GetProperty("status").GetString().ShouldBe("ok");
            AssertError(await QuoteAsync(draft, $"UNKNOWN-{i}"), "PROMO_INVALID");
        }
        AssertError(await QuoteAsync(draft, "FIX30"), "PROMO_INVALID");
        var logged = fx.Api.Logs.Events.Select(log => log.RenderMessage()).ToArray();
        logged.ShouldNotContain(message => message.Contains("UNKNOWN-0", StringComparison.Ordinal)
            || message.Contains("FIX30", StringComparison.Ordinal));
    }

    internal static async Task<JsonElement> QuoteAsync(CheckoutFixture draft, string code)
    {
        using var response = await draft.Customer.PostAsJsonAsync(OrderingTestData.QuotePath, draft.Draft(promoCode: code), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await OrderingTestData.JsonAsync(response, Ct);
    }

    private static void AssertError(JsonElement body, string code)
    {
        body.GetProperty("promo").GetProperty("status").GetString().ShouldBe("err");
        body.GetProperty("promo").GetProperty("message").GetString().ShouldBe(code);
        body.GetProperty("discount").GetInt64().ShouldBe(0);
    }
}
