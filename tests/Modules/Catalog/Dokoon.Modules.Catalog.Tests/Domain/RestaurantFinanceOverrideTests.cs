using Dokoon.Modules.Catalog.Domain.Restaurants;

namespace Dokoon.Modules.Catalog.Tests.Domain;

public sealed class RestaurantFinanceOverrideTests
{
    [Fact]
    public void Rejects_out_of_range_values_without_changing_the_restaurant()
    {
        var restaurant = Restaurant.Create(Ids.New(), new RestaurantDetails("New restaurant", null, "123 Central district",
            GeoPoint.Create(35.7, 51.4).Value, null), Ids.New(), 0, TimeProvider.System.GetUtcNow()).Value;

        restaurant.SetFinanceOverrides(6.5m, 2_500_000).IsSuccess.ShouldBeTrue();
        restaurant.SetFinanceOverrides(6.51m, -1).IsFailure.ShouldBeTrue();
        restaurant.CommissionPercent.ShouldBe(6.5m);
        restaurant.DebtCapOverride.ShouldBe(2_500_000);
        restaurant.SetFinanceOverrides(null, null).IsSuccess.ShouldBeTrue();
        restaurant.CommissionPercent.ShouldBe(Restaurant.DefaultCommissionPercent);
    }
}
