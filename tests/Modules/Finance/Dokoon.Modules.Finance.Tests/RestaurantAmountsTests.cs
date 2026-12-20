using Dokoon.Modules.Finance.Domain;

namespace Dokoon.Modules.Finance.Tests;

public sealed class RestaurantAmountsTests
{
    [Theory]
    [InlineData(500_000, 50_000, 0, 0, false, true, 550_000, 66_000, 434_000)]
    [InlineData(500_000, 50_000, 0, 550_000, true, false, 550_000, 66_000, -66_000)]
    [InlineData(500_009, 0, 0, 0, false, false, 500_009, 60_001, 440_008)]
    [InlineData(500_000, 50_000, 30_000, 520_000, true, false, 550_000, 66_000, -36_000)]
    public void Uses_order_rate_and_deducts_only_cash_held_by_the_restaurant(long items, long delivery, long promo,
        long cashHeld, bool cash, bool dokoonCourier, long gross, long commission, long net)
    {
        var amounts = RestaurantAmounts.Calculate(items, delivery, items + delivery - promo, 12m, cash, cashHeld, dokoonCourier);
        amounts.GrossTotal.ShouldBe(gross);
        amounts.Commission.ShouldBe(commission);
        amounts.Net.ShouldBe(net);
    }
}
