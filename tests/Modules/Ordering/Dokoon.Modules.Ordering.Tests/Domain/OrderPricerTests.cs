using Dokoon.Modules.Ordering.Domain.Pricing;

namespace Dokoon.Modules.Ordering.Tests.Domain;

public sealed class OrderPricerTests
{
    private readonly CartRestaurant _restaurant = new(Ids.New(), true, 20_000);

    private MenuItem Food(long price = 100_000, bool available = true, params OptionGroup[] groups)
        => new(Ids.New(), _restaurant.Id, "Pizza", price, available, groups);

    [Fact]
    public void Uses_current_menu_price_and_adds_paid_options_and_delivery()
    {
        var option = new MenuOption(Ids.New(), "Cheese", 15_000);
        var discounted = Food(80_000, true, new OptionGroup(Ids.New(), 0, 1, [option]));

        var quote = OrderPricer.Price(_restaurant, [discounted], [new(discounted.Id, 2, [option.Id]), new(discounted.Id, 1, [])], 0).Value;

        quote.Lines.Select(line => line.UnitPrice).ShouldBe([95_000L, 80_000L]);
        quote.Lines.Select(line => line.Total).ShouldBe([190_000L, 80_000L]);
        quote.ItemsTotal.ShouldBe(270_000);
        quote.DeliveryFee.ShouldBe(20_000);
        quote.Discount.ShouldBe(0);
        quote.Total.ShouldBe(290_000);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Unavailable_food_or_option_excludes_its_line_from_totals(bool foodAvailable, bool optionAvailable)
    {
        var side = Food(30_000);
        var option = new MenuOption(Ids.New(), "Cheese", 15_000, optionAvailable);
        var main = Food(100_000, foodAvailable, new OptionGroup(Ids.New(), 0, 1, [option]));

        var quote = OrderPricer.Price(_restaurant, [main, side], [new(main.Id, 1, [option.Id]), new(side.Id, 1, [])], 0).Value;

        quote.Lines[0].Available.ShouldBeFalse();
        quote.Lines[1].Available.ShouldBeTrue();
        quote.ItemsTotal.ShouldBe(30_000);
        quote.Total.ShouldBe(50_000);
    }

    [Theory]
    [InlineData("min")]
    [InlineData("max")]
    [InlineData("duplicate")]
    [InlineData("different food")]
    [InlineData("extras disabled")]
    public void Invalid_option_selections_return_OPTION_INVALID(string variant)
    {
        var option = new MenuOption(Ids.New(), "Cheese", 15_000);
        var second = new MenuOption(Ids.New(), "Sauce", 0);
        var unrelated = new MenuOption(Ids.New(), "Pickles", 0);
        var otherFood = Food(80_000, true, new OptionGroup(Ids.New(), 0, 1, [unrelated]));
        var group = new OptionGroup(Ids.New(), variant == "min" ? 1 : 0, variant == "duplicate" ? 2 : 1, [option, second]);
        var food = Food(100_000, true, group);
        Guid[] selected = variant switch
        {
            "min" => [],
            "max" => [option.Id, second.Id],
            "duplicate" => [option.Id, option.Id],
            "different food" => [unrelated.Id],
            _ => [second.Id],
        };

        var result = OrderPricer.Price(_restaurant with { AllowExtras = variant != "extras disabled" },
            [food, otherFood], [new(food.Id, 1, selected)], 0);

        result.Error.Code.ShouldBe("OPTION_INVALID");
    }

    [Fact]
    public void A_cart_has_no_line_limit()
    {
        var menu = Enumerable.Range(0, 200).Select(_ => Food()).ToArray();
        var lines = menu.Select(item => new DraftLine(item.Id, 1, [])).ToArray();

        OrderPricer.Price(_restaurant, menu, lines, 0).Value.Lines.Count.ShouldBe(200);
    }

    [Fact]
    public void A_total_that_does_not_fit_is_refused_instead_of_wrapping_around()
    {
        var food = Food() with { Price = long.MaxValue / 1_000 };

        OrderPricer.Price(_restaurant, [food], [new(food.Id, int.MaxValue, [])], 0).Error.Code.ShouldBe(CommonErrors.BadRequest.Code);
    }

    [Fact]
    public void An_unknown_food_is_unavailable()
    {
        var menu = new[] { Food() };
        var lines = new[] { new DraftLine(Ids.New(), 1, []) };

        OrderPricer.Price(_restaurant, menu, lines, 0).Error.Code.ShouldBe("ITEM_UNAVAILABLE");
    }

    [Fact]
    public void A_food_from_another_restaurant_is_unavailable()
    {
        var food = Food() with { RestaurantId = Ids.New() };

        OrderPricer.Price(_restaurant, [food], [new(food.Id, 1, [])], 0).Error.Code.ShouldBe("ITEM_UNAVAILABLE");
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(500, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public void Quantity_only_has_to_be_positive(int quantity, bool expected)
    {
        var food = Food();

        OrderPricer.Price(_restaurant, [food], [new(food.Id, quantity, [])], 0).IsSuccess.ShouldBe(expected);
    }
}
