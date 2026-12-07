using Dokoon.Modules.Catalog.Domain.Menu;

namespace Dokoon.Modules.Catalog.Tests.Domain;

/// <summary>E4 T5 (B-25, D-131): the per-food discount.</summary>
public sealed class FoodDiscountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private static Food New(long price = 200_000, DiscountInput? discount = null)
        => Food.Create(Ids.New(), new FoodDetails("Pizza", null, price, Ids.New(), null, true), null, discount, Now).Value;

    [Theory]
    [InlineData(200_000, 180_000, 10)]
    [InlineData(200_000, 199_999, 0)]
    [InlineData(200_000, 1, 99)]
    [InlineData(300, 200, 33)]
    [InlineData(100_000_000, 99_000_000, 1)]
    public void Percent_off_is_floored(long basePrice, long price, int percent)
        => FoodDiscount.PercentOff(basePrice, price).ShouldBe(percent);

    [Theory]
    [InlineData(198_000)] // 1%
    [InlineData(20_000)] // 90%
    [InlineData(150_000)]
    public void A_discount_between_1_and_90_percent_is_valid(long price)
    {
        var d = FoodDiscount.Create(200_000, new DiscountInput(price, DiscountLabel.Festival, Now.AddDays(1)), Now).Value;

        (d.Price, d.Label, d.EndsAt).ShouldBe((price, DiscountLabel.Festival, (DateTimeOffset?)Now.AddDays(1)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(200_000)] // not below the base price
    [InlineData(250_000)]
    [InlineData(198_001)] // 0% after floor
    public void Prices_breaking_the_rules_are_discount_invalid(long price)
        => FoodDiscount.Create(200_000, new DiscountInput(price, DiscountLabel.Special, null), Now).Error.Code.ShouldBe("DISCOUNT_INVALID");

    [Fact]
    public void More_than_90_percent_off_is_discount_invalid()
        => FoodDiscount.Create(200_000, new DiscountInput(18_000, DiscountLabel.Special, null), Now).Error.Code.ShouldBe("DISCOUNT_INVALID");

    [Fact]
    public void An_end_in_the_past_or_now_is_discount_invalid()
    {
        FoodDiscount.Create(200_000, new DiscountInput(150_000, DiscountLabel.Special, Now), Now).Error.Code.ShouldBe("DISCOUNT_INVALID");
        FoodDiscount.Create(200_000, new DiscountInput(150_000, DiscountLabel.Special, Now.AddSeconds(-1)), Now).Error.Code.ShouldBe("DISCOUNT_INVALID");
    }

    [Fact]
    public void A_discount_without_end_is_active_forever()
    {
        var d = FoodDiscount.Create(200_000, new DiscountInput(150_000, DiscountLabel.Special, null), Now).Value;

        d.IsActiveAt(Now.AddYears(5)).ShouldBeTrue();
    }

    [Fact]
    public void A_discount_stops_counting_at_its_end()
    {
        var d = FoodDiscount.Create(200_000, new DiscountInput(150_000, DiscountLabel.Special, Now.AddHours(1)), Now).Value;

        d.IsActiveAt(Now.AddMinutes(59)).ShouldBeTrue();
        d.IsActiveAt(Now.AddHours(1)).ShouldBeFalse();
    }

    [Fact]
    public void A_food_with_a_discount_charges_the_discount_price_until_it_ends()
    {
        var f = New(discount: new DiscountInput(150_000, DiscountLabel.Special, Now.AddHours(1)));

        f.DiscountAt(Now).ShouldNotBeNull().Price.ShouldBe(150_000);
        f.CustomerPriceAt(Now).ShouldBe(150_000);
        f.DiscountAt(Now.AddHours(2)).ShouldBeNull();
        f.CustomerPriceAt(Now.AddHours(2)).ShouldBe(200_000);
        f.Discount.ShouldNotBeNull();
    }

    [Fact]
    public void Create_with_a_bad_discount_fails()
        => Food.Create(Ids.New(), new FoodDetails("Pizza", null, 200_000, Ids.New(), null, true), null,
            new DiscountInput(200_000, DiscountLabel.Special, null), Now).Error.Code.ShouldBe("DISCOUNT_INVALID");

    [Fact]
    public void Update_with_null_discount_removes_it()
    {
        var f = New(discount: new DiscountInput(150_000, DiscountLabel.Special, null));

        f.Update(new FoodDetails("Pizza", null, 200_000, f.CategoryId, null, true), null, null, Now).IsSuccess.ShouldBeTrue();

        f.Discount.ShouldBeNull();
    }

    [Fact]
    public void Update_with_a_new_discount_replaces_it()
    {
        var f = New(discount: new DiscountInput(150_000, DiscountLabel.Special, null));

        f.Update(new FoodDetails("Pizza", null, 200_000, f.CategoryId, null, true), null,
            new DiscountInput(120_000, DiscountLabel.Festival, Now.AddDays(2)), Now).IsSuccess.ShouldBeTrue();

        (f.Discount!.Price, f.Discount.Label).ShouldBe((120_000L, DiscountLabel.Festival));
    }

    [Fact]
    public void A_new_base_price_not_above_the_discount_price_is_discount_invalid()
    {
        var f = New(discount: new DiscountInput(150_000, DiscountLabel.Special, null));

        f.Update(new FoodDetails("Pizza", null, 150_000, f.CategoryId, null, true), null,
            new DiscountInput(150_000, DiscountLabel.Special, null), Now).Error.Code.ShouldBe("DISCOUNT_INVALID");

        f.Price.ShouldBe(200_000);
    }

    [Fact]
    public void End_discount_removes_it_and_is_idempotent()
    {
        var f = New(discount: new DiscountInput(150_000, DiscountLabel.Special, null));

        f.EndDiscount(Now);
        f.EndDiscount(Now);

        f.Discount.ShouldBeNull();
        f.CustomerPriceAt(Now).ShouldBe(200_000);
    }

    [Fact]
    public void The_sweeper_clears_only_expired_discounts()
    {
        var expiring = New(discount: new DiscountInput(150_000, DiscountLabel.Special, Now.AddHours(1)));
        var forever = New(discount: new DiscountInput(150_000, DiscountLabel.Special, null));
        var none = New();

        expiring.ClearExpiredDiscount(Now).ShouldBeFalse();
        expiring.ClearExpiredDiscount(Now.AddHours(1)).ShouldBeTrue();
        expiring.Discount.ShouldBeNull();
        expiring.ClearExpiredDiscount(Now.AddHours(2)).ShouldBeFalse();
        forever.ClearExpiredDiscount(Now.AddYears(1)).ShouldBeFalse();
        none.ClearExpiredDiscount(Now).ShouldBeFalse();
    }
}
