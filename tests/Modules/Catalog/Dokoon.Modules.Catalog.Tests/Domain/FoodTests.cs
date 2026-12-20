using Dokoon.Modules.Catalog.Domain.Menu;

namespace Dokoon.Modules.Catalog.Tests.Domain;

/// <summary>E4 T5 (B-24): categories, foods and option groups.</summary>
public sealed class FoodTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Restaurant = Ids.New();
    private static readonly Guid Category = Ids.New();

    private static FoodDetails Details(string name = "Kebab", long price = 250_000, string? description = "Grilled", bool available = true)
        => new(name, description, price, Category, "kebab", available);

    private static OptionGroupInput Size(Guid? id = null, Guid? smallId = null)
        => new(id, "Size", true, 1, [new OptionItemInput(smallId, "Small", 0), new OptionItemInput(null, "Large", 40_000)]);

    private static OptionGroupInput Sauce(long price = 0)
        => new(null, "Sauce", false, 2, [new OptionItemInput(null, "Garlic", price), new OptionItemInput(null, "Chili", 0)]);

    private static Food New(IReadOnlyList<OptionGroupInput>? groups = null, DiscountInput? discount = null)
        => Food.Create(Restaurant, Details(), groups, discount, Now).Value;

    // ----- categories

    [Fact]
    public void A_category_trims_its_label()
    {
        var c = MenuCategory.Create(Restaurant, "  Drinks  ", 3, Now).Value;

        (c.RestaurantId, c.Label, c.Sort, c.CreatedAt).ShouldBe((Restaurant, "Drinks", 3, Now));
        c.Id.ShouldNotBe(Guid.Empty);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_category_label_is_invalid(string label)
        => MenuCategory.Create(Restaurant, label, 1, Now).Error.Code.ShouldBe("NAME_INVALID");

    [Fact]
    public void A_category_label_over_40_is_invalid()
        => MenuCategory.Create(Restaurant, new string('x', 41), 1, Now).Error.Code.ShouldBe("NAME_INVALID");

    [Fact]
    public void A_category_can_be_renamed_with_the_same_rules()
    {
        var c = MenuCategory.Create(Restaurant, "Drinks", 1, Now).Value;

        c.Rename(" Cold drinks ").IsSuccess.ShouldBeTrue();
        c.Label.ShouldBe("Cold drinks");
        c.Rename("").Error.Code.ShouldBe("NAME_INVALID");
        c.Label.ShouldBe("Cold drinks");
    }

    [Theory]
    [InlineData(double.NaN, 1, "rating")]
    [InlineData(double.PositiveInfinity, 1, "rating")]
    [InlineData(double.NegativeInfinity, 1, "rating")]
    [InlineData(-0.01, 1, "rating")]
    [InlineData(5.01, 1, "rating")]
    [InlineData(4, -1, "count")]
    public void Invalid_rating_updates_leave_both_fields_unchanged(double rating, int count, string parameter)
    {
        var food = New();
        food.SetRating(4.25, 8);

        Should.Throw<ArgumentOutOfRangeException>(() => food.SetRating(rating, count)).ParamName.ShouldBe(parameter);
        (food.Rating, food.ReviewCount).ShouldBe((4.25, 8));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 1)]
    public void Rating_bounds_are_inclusive(double rating, int count)
    {
        var food = New();
        food.SetRating(rating, count);

        (food.Rating, food.ReviewCount).ShouldBe((rating, count));
    }

    // ----- food fields

    [Fact]
    public void A_new_food_keeps_its_fields_and_normalized_search_text()
    {
        var f = Food.Create(Restaurant, Details(name: "  \u0643\u0628\u0627\u0628  "), null, null, Now).Value;

        f.RestaurantId.ShouldBe(Restaurant);
        f.CategoryId.ShouldBe(Category);
        f.Name.ShouldBe("\u0643\u0628\u0627\u0628");
        f.SearchText.ShouldBe("\u06A9\u0628\u0627\u0628");
        (f.Description, f.Price, f.Art, f.Available).ShouldBe(("Grilled", 250_000L, "kebab", true));
        f.Groups.ShouldBeEmpty();
        f.Discount.ShouldBeNull();
        f.PhotoStatus.ShouldBe(PhotoStatus.None);
        (f.CreatedAt, f.UpdatedAt, f.DeletedAt).ShouldBe((Now, Now, (DateTimeOffset?)null));
    }

    [Theory]
    [InlineData("K")]
    [InlineData("  ")]
    public void A_name_under_two_characters_is_invalid(string name)
        => Food.Create(Restaurant, Details(name: name), null, null, Now).Error.Code.ShouldBe("NAME_INVALID");

    [Fact]
    public void A_name_over_80_is_invalid()
        => Food.Create(Restaurant, Details(name: new string('x', 81)), null, null, Now).Error.Code.ShouldBe("NAME_INVALID");

    [Fact]
    public void A_description_over_300_is_invalid()
        => Food.Create(Restaurant, Details(description: new string('x', 301)), null, null, Now).IsFailure.ShouldBeTrue();

    [Fact]
    public void A_blank_description_becomes_null()
        => Food.Create(Restaurant, Details(description: "   "), null, null, Now).Value.Description.ShouldBeNull();

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100_000_001)]
    public void A_price_out_of_range_is_invalid(long price)
        => Food.Create(Restaurant, Details(price: price), null, null, Now).Error.Code.ShouldBe("PRICE_INVALID");

    [Theory]
    [InlineData(1)]
    [InlineData(100_000_000)]
    public void Price_limits_are_inclusive(long price)
        => Food.Create(Restaurant, Details(price: price), null, null, Now).IsSuccess.ShouldBeTrue();

    // ----- option groups

    [Fact]
    public void Groups_get_server_ids_and_keep_their_order()
    {
        var f = New([Size(), Sauce()]);

        f.Groups.Select(g => g.Title).ShouldBe(["Size", "Sauce"]);
        f.Groups.ShouldAllBe(g => g.Id != Guid.Empty);
        f.Groups.SelectMany(g => g.Options).ShouldAllBe(o => o.Id != Guid.Empty && o.Available);
        f.Groups.SelectMany(g => g.Options).Select(o => o.Id).Distinct().Count().ShouldBe(4);
    }

    [Fact]
    public void Ids_from_the_client_are_not_trusted_on_create()
    {
        var foreign = Ids.New();

        var f = New([Size(id: foreign, smallId: foreign)]);

        f.Groups[0].Id.ShouldNotBe(foreign);
        f.Groups[0].Options[0].Id.ShouldNotBe(foreign);
    }

    [Fact]
    public void Min_is_one_for_a_required_group_and_zero_otherwise()
    {
        var f = New([Size(), Sauce()]);

        f.Groups[0].Min.ShouldBe(1);
        f.Groups[1].Min.ShouldBe(0);
    }

    [Fact]
    public void A_group_with_a_paid_option_is_extra()
    {
        New([Size()]).Groups[0].IsExtra.ShouldBeTrue();
        New([Sauce(price: 0)]).Groups[0].IsExtra.ShouldBeFalse();
        New([Sauce(price: 5_000)]).Groups[0].IsExtra.ShouldBeTrue();
    }

    public static TheoryData<OptionGroupInput> InvalidGroups => new()
    {
        new OptionGroupInput(null, "", false, 1, [new(null, "A", 0)]),
        new OptionGroupInput(null, new string('x', 41), false, 1, [new(null, "A", 0)]),
        new OptionGroupInput(null, "No options", false, 1, []),
        new OptionGroupInput(null, "Too many", false, 1, Enumerable.Range(0, 21).Select(i => new OptionItemInput(null, "O" + i, 0)).ToArray()),
        new OptionGroupInput(null, "Empty name", false, 1, [new(null, " ", 0)]),
        new OptionGroupInput(null, "Long name", false, 1, [new(null, new string('x', 41), 0)]),
        new OptionGroupInput(null, "Negative", false, 1, [new(null, "A", -1)]),
        new OptionGroupInput(null, "Max zero", false, 0, [new(null, "A", 0)]),
        new OptionGroupInput(null, "Max over options", false, 3, [new(null, "A", 0), new(null, "B", 0)]),
        new OptionGroupInput(null, "Max over eight", false, 9, Enumerable.Range(0, 10).Select(i => new OptionItemInput(null, "O" + i, 0)).ToArray()),
    };

    [Theory]
    [MemberData(nameof(InvalidGroups))]
    public void Invalid_groups_are_option_group_invalid(OptionGroupInput group)
        => Food.Create(Restaurant, Details(), [group], null, Now).Error.Code.ShouldBe("OPTION_GROUP_INVALID");

    [Fact]
    public void More_than_ten_groups_are_invalid()
        => Food.Create(Restaurant, Details(), Enumerable.Range(0, 11).Select(_ => Sauce()).ToArray(), null, Now)
            .Error.Code.ShouldBe("OPTION_GROUP_INVALID");

    [Fact]
    public void Max_may_equal_the_number_of_options_up_to_eight()
    {
        var eight = new OptionGroupInput(null, "Toppings", false, 8, Enumerable.Range(0, 12).Select(i => new OptionItemInput(null, "T" + i, 1_000)).ToArray());

        New([eight]).Groups[0].Max.ShouldBe(8);
    }

    // ----- update

    [Fact]
    public void Update_replaces_the_fields_and_bumps_updated_at()
    {
        var f = New();
        var later = Now.AddMinutes(5);

        f.Update(new FoodDetails("Kebab XL", null, 300_000, Category, null, false), null, null, later).IsSuccess.ShouldBeTrue();

        (f.Name, f.Description, f.Price, f.Art, f.Available, f.UpdatedAt).ShouldBe(("Kebab XL", (string?)null, 300_000L, (string?)null, false, later));
    }

    [Fact]
    public void Update_keeps_ids_of_groups_and_options_of_this_food_and_replaces_foreign_ones()
    {
        var f = New([Size()]);
        var group = f.Groups[0];
        var small = group.Options[0];
        var foreign = Ids.New();
        var edited = new OptionGroupInput(group.Id, "Portion", true, 1,
            [new OptionItemInput(small.Id, "Regular", 0), new OptionItemInput(foreign, "Double", 90_000)]);

        f.Update(Details(), [edited], null, Now).IsSuccess.ShouldBeTrue();

        f.Groups[0].Id.ShouldBe(group.Id);
        f.Groups[0].Title.ShouldBe("Portion");
        f.Groups[0].Options[0].Id.ShouldBe(small.Id);
        f.Groups[0].Options[0].Name.ShouldBe("Regular");
        f.Groups[0].Options[1].Id.ShouldNotBe(foreign);
    }

    [Fact]
    public void Update_with_null_groups_keeps_the_current_groups()
    {
        var f = New([Size()]);
        var before = f.Groups[0].Id;

        f.Update(Details(name: "Renamed"), null, null, Now).IsSuccess.ShouldBeTrue();

        f.Groups.Single().Id.ShouldBe(before);
    }

    [Fact]
    public void Update_with_an_empty_list_removes_all_groups()
    {
        var f = New([Size()]);

        f.Update(Details(), [], null, Now).IsSuccess.ShouldBeTrue();

        f.Groups.ShouldBeEmpty();
    }

    [Fact]
    public void A_failed_update_changes_nothing()
    {
        var f = New([Size()]);

        f.Update(Details(name: "X", price: 1), [], null, Now.AddMinutes(1)).IsFailure.ShouldBeTrue();

        (f.Name, f.Price, f.Groups.Count, f.UpdatedAt).ShouldBe(("Kebab", 250_000L, 1, Now));
    }

    // ----- availability and delete

    [Fact]
    public void Availability_can_be_switched()
    {
        var f = New();

        f.SetAvailable(false, Now.AddMinutes(1));

        f.Available.ShouldBeFalse();
        f.UpdatedAt.ShouldBe(Now.AddMinutes(1));
    }

    [Fact]
    public void Delete_is_soft_and_idempotent()
    {
        var f = New();

        f.Delete(Now.AddHours(1));
        f.Delete(Now.AddHours(2));

        f.IsDeleted.ShouldBeTrue();
        f.DeletedAt.ShouldBe(Now.AddHours(1));
    }
}
