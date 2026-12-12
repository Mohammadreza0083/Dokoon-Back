using Dokoon.Modules.Catalog.Contracts;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Catalog;

public sealed class CatalogCheckoutContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly CatalogTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0.01, true)]
    [InlineData(0.09, false)]
    public async Task Delivery_uses_the_catalog_radius(double distanceLatitude, bool expected)
    {
        var city = await _data.CityAsync(Ct);
        var restaurant = await _data.RestaurantAsync(city, Ct, dLat: 0.005, dLng: 0.05);
        using var scope = fx.Api.Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<IRestaurantCatalog>();

        (await catalog.DeliversToAsync(restaurant.Id, city.At(0.005 + distanceLatitude, 0.05), Ct)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Manager_lookup_includes_inactive_restaurants(bool active)
    {
        var city = await _data.CityAsync(Ct);
        var manager = Ids.New();
        var restaurant = await _data.RestaurantAsync(city, Ct, manager: manager, active: active);
        using var scope = fx.Api.Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<IRestaurantCatalog>();

        (await catalog.RestaurantOfManagerAsync(manager, Ct)).ShouldBe(restaurant.Id);
        (await catalog.RestaurantOfManagerAsync(Ids.New(), Ct)).ShouldBeNull();
    }
}
