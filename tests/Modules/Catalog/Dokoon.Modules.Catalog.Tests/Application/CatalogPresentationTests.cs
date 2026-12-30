using System.Text.Json;
using Dokoon.Modules.Catalog.Application.Discovery;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Finance.Contracts;

namespace Dokoon.Modules.Catalog.Tests.Application;

public sealed class CatalogPresentationTests
{
    [Fact]
    public void Dokoon_delivery_fee_is_omitted_without_a_customer_location_but_own_fee_is_known()
    {
        var now = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
        var details = new RestaurantDetails("Kitchen", null, "Test address", GeoPoint.Create(35.7, 51.4).Value, null);
        var restaurant = Restaurant.Create(Ids.New(), details, Ids.New(), 25_000L, now).Value;
        var presentation = new CatalogPresentation(new FixedDeliveryFeePolicy(), Substitute.For<IFavoriteRestaurants>());
        CourierFeeTier[] tiers = [new(3, 10_000), new(null, 30_000)];

        var unknown = presentation.Card(restaurant, null, now, tiers: tiers);
        unknown.Fee.ShouldBeNull();
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(unknown, JsonSerializerOptions.Web));
        json.RootElement.TryGetProperty("fee", out _).ShouldBeFalse();
        presentation.Card(restaurant, 4, now, tiers: tiers).Fee.ShouldBe(30_000L);
        restaurant.UpdateSettings(true, true, 20, 30, "own", ownCourierFee: 12_000).IsSuccess.ShouldBeTrue();
        presentation.Card(restaurant, null, now, tiers: tiers).Fee.ShouldBe(12_000L);
        restaurant.SetOwnCourierAvailability(false, now).IsSuccess.ShouldBeTrue();
        presentation.Card(restaurant, null, now, tiers: tiers).Fee.ShouldBeNull();
    }

    [Fact]
    public void The_public_restaurant_card_rounds_the_rating_without_changing_the_stored_average()
    {
        var now = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
        var details = new RestaurantDetails("Kitchen", "Italian", "Main street 1",
            GeoPoint.Create(35.7, 51.4).Value, "02112345678");
        var restaurant = Restaurant.Create(Ids.New(), details, Ids.New(), 25_000L, now).Value;
        const double average = 11.0 / 3;
        restaurant.SetRating(average, 3);
        var presentation = new CatalogPresentation(new FixedDeliveryFeePolicy(), Substitute.For<IFavoriteRestaurants>());

        var card = presentation.Card(restaurant, null, now);

        card.Reviews.ShouldBe(3);
        card.Rating.ShouldBe(3.7, 0.0001, "the public card should show the rating to one decimal place");
        restaurant.Rating.ShouldBe(average, 0.0001);
    }

    [Fact]
    public void A_food_rounds_the_rating_like_the_restaurant_card()
    {
        var now = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
        var food = Food.Create(Ids.New(), new FoodDetails("Pizza", null, 200_000, Ids.New(), null, true), null, null, now).Value;
        food.SetRating(11.0 / 3, 3);

        CatalogPresentation.Food(food, true, now).Rating.ShouldBe(3.7, 0.0001);
    }

    [Fact]
    public void A_food_describes_its_running_discount_until_it_ends()
    {
        var now = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
        var food = Food.Create(Ids.New(), new FoodDetails("Pizza", null, 320_000, Ids.New(), null, true), null,
            new DiscountInput(285_000, DiscountLabel.Festival, now.AddHours(1)), now).Value;

        var running = CatalogPresentation.Food(food, true, now).Discount.ShouldNotBeNull();
        (running.Percent, running.Label, running.EndsAt).ShouldBe((10, "festival", now.AddHours(1)));
        CatalogPresentation.Food(food, true, now.AddHours(1)).Discount.ShouldBeNull();
    }

    [Fact]
    public void A_card_names_who_delivers_and_whether_the_point_is_in_range()
    {
        var now = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
        var details = new RestaurantDetails("Kitchen", null, "Test address", GeoPoint.Create(35.7, 51.4).Value, null);
        var restaurant = Restaurant.Create(Ids.New(), details, Ids.New(), 25_000L, now).Value;
        restaurant.Activate();
        var presentation = new CatalogPresentation(new FixedDeliveryFeePolicy(), Substitute.For<IFavoriteRestaurants>(),
            options: new CatalogOptions { MaxDeliveryKm = 8 });
        (string?, bool, bool) Read(double? km)
        {
            var card = presentation.Card(restaurant, km, now);
            return (card.DeliveryProvider, card.DeliveryAvailable, card.PickupAvailable);
        }

        Read(null).ShouldBe(("LOGHMECHI", true, true));
        Read(8).ShouldBe(("LOGHMECHI", true, true));
        Read(8.1).ShouldBe(("LOGHMECHI", false, true));

        restaurant.UpdateSettings(true, true, 20, 30, "own", true, 12_000, 3).IsSuccess.ShouldBeTrue();
        Read(3).ShouldBe(("RESTAURANT", true, true));
        Read(3.1).ShouldBe(("RESTAURANT", false, true));

        restaurant.SetOwnCourierAvailability(false, now).IsSuccess.ShouldBeTrue();
        Read(5).ShouldBe(("LOGHMECHI", true, true));
        restaurant.UpdateSettings(true, true, 20, 30, "own", false).IsSuccess.ShouldBeTrue();
        Read(1).ShouldBe((null, false, true));
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(presentation.Card(restaurant, 1, now), JsonSerializerOptions.Web));
        json.RootElement.GetProperty("deliveryProvider").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("top_rated")]
    [InlineData("discounted")]
    [InlineData("new")]
    public void Every_home_section_has_a_persian_title_that_settings_may_replace(string id)
    {
        var settings = new HomeOptions();
        settings.Title(id).ShouldMatch("[\u0600-\u06FF]");
        settings.Sections[id] = new HomeOptions.SectionOptions { Title = "Custom" };
        settings.Title(id).ShouldBe("Custom");
    }
}
