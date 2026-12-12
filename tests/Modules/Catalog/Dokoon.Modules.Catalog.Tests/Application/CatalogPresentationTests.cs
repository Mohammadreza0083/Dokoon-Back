using Dokoon.Modules.Catalog.Application.Discovery;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Customers.Contracts;

namespace Dokoon.Modules.Catalog.Tests.Application;

public sealed class CatalogPresentationTests
{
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
