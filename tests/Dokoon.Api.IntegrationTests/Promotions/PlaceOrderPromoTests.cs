using System.Net;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Promotions;

public sealed class PlaceOrderPromoTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("cash", "FIX30", 30_000)]
    [InlineData("cash", "MISSING", 0)]
    [InlineData("online", "FIX30", 30_000)]
    public async Task Placement_carries_the_discount_into_the_order_reservation_and_payment(string method, string code, long discount)
    {
        var draft = await new OrderingTestData(fx).CheckoutAsync(Ct);
        var data = new PromotionTestData(fx);
        if (method == "online")
        {
            var payments = new PaymentTestData(fx);
            await payments.EnableAsync("zibal", 1, Ct);
            payments.ScriptStart(PaymentTestData.NewTrackId());
        }

        var fixedCode = "FIX30-" + draft.City.CityId.ToString("N")[^12..].ToUpperInvariant();
        var promoId = await data.PromoAsync(fixedCode, Ct, restaurants: [draft.Restaurant.Id]);
        using var response = await OrderingTestData.PlaceAsync(draft.Customer,
            draft.Draft(payMethod: method, promoCode: code == "FIX30" ? fixedCode : code), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var order = (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("order");
        var id = order.GetProperty("id").GetGuid();
        order.GetProperty("totals").GetProperty("discount").GetInt64().ShouldBe(discount);
        await using var db = data.Db();
        var reservations = await db.PromoReservations.Where(r => r.OrderId == id).ToListAsync(Ct);
        if (discount == 0)
        {
            reservations.ShouldBeEmpty();
        }
        else
        {
            var reservation = reservations.ShouldHaveSingleItem();
            reservation.Status.ShouldBe("reserved");
            reservation.Discount.ShouldBe(discount);
            reservation.PromoId.ShouldBe(promoId);
        }
        if (method == "online")
        {
            await using var payments = PaymentsDbContext.Create(fx.AppConnection);
            var payment = await payments.Payments.SingleAsync(p => p.OrderId == id, Ct);
            payment.AmountToman.ShouldBe(220_000 - discount);
        }
    }
}
