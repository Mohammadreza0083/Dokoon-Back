using System.Text.Json;
using Dokoon.Modules.Catalog.Application.Discovery;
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
}
