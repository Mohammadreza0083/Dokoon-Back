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
        long cashHeld, bool cash, bool loghmechiCourier, long gross, long commission, long net)
    {
        var amounts = RestaurantAmounts.Calculate(items, delivery, items + delivery - promo, 12m, cash, cashHeld, loghmechiCourier);
        amounts.GrossTotal.ShouldBe(gross);
        amounts.Commission.ShouldBe(commission);
        amounts.Net.ShouldBe(net);
    }

    [Theory]
    [InlineData(false, 0, 0, 490000)]
    [InlineData(false, 10, 5000, 485000)]
    [InlineData(false, 100, 50000, 440000)]
    [InlineData(true, 10, 0, 440000)]
    public void New_orders_apply_restaurant_and_courier_commission_once(bool dokoon, int rate, long courier, long net)
    {
        var result = RestaurantAmounts.Calculate(500000, 50000, 550000, 12m, false, 0, dokoon, rate);
        result.Commission.ShouldBe(60000);
        result.CourierCommission.ShouldBe(courier);
        result.Net.ShouldBe(net);
    }

    [Fact]
    public void New_cash_order_offsets_all_cash_held_by_restaurant()
    {
        var result = RestaurantAmounts.Calculate(500000, 50000, 550000, 12m, true, 550000, false, 10m);
        result.Net.ShouldBe(-65000);
        result.CashReceivedByRestaurant.ShouldBe(550000);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rescue_difference_reduces_restaurant_net_without_changing_customer_total_or_commission(bool cash)
    {
        var result = RestaurantAmounts.Calculate(500000, 50000, 550000, 12m, cash, 0, true, 10m, 20000);
        result.CustomerPays.ShouldBe(550000);
        result.Commission.ShouldBe(60000);
        result.CourierRescueDiff.ShouldBe(20000);
        result.Net.ShouldBe(420000);
    }
}
