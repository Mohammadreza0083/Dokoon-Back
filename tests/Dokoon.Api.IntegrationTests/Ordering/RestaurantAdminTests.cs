using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class RestaurantAdminTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Restaurant_admin_routes_default_to_deny_and_apply_trusted_city_scope()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        var (signedIn, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "partners.review", "catalog.photos.review");
        using var actor = signedIn;
        using var denied = await actor.GetAsync("/v1/admin/restaurants", ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var shopUser = await manager.GetAsync("/v1/admin/restaurants", ct);
        shopUser.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var host = fx.CreatePaymentApi(configureServices: services =>
            services.AddSingleton<IAdminCityScope>(new CityScope(data.Restaurant.CityId)));
        using var cityAdmin = host.Client();
        cityAdmin.DefaultRequestHeaders.Authorization = actor.DefaultRequestHeaders.Authorization;
        var restaurants = await cityAdmin.GetFromJsonAsync<JsonElement>("/v1/admin/restaurants", ct);
        restaurants.GetProperty("total").GetInt32().ShouldBe(1);
        var detail = await cityAdmin.GetFromJsonAsync<JsonElement>($"/v1/admin/restaurants/{data.Restaurant.Id}", ct);
        detail.GetProperty("id").GetGuid().ShouldBe(data.Restaurant.Id);
        detail.GetProperty("menu")[0].GetProperty("count").GetInt32().ShouldBe(1);
        var other = await new OrderingTestData(fx).Catalog.CityAsync(ct);
        var scopedRestaurants = await cityAdmin.GetFromJsonAsync<JsonElement>($"/v1/admin/restaurants?cityId={other.CityId}", ct);
        scopedRestaurants.GetProperty("total").GetInt32().ShouldBe(1);
        scopedRestaurants.GetProperty("items")[0].GetProperty("id").GetGuid().ShouldBe(data.Restaurant.Id);
        var registrations = await cityAdmin.GetFromJsonAsync<JsonElement>($"/v1/admin/registration-requests?kind=RESTAURANT&cityId={other.CityId}", ct);
        registrations.GetProperty("total").GetInt32().ShouldBe(0);
        var photos = await cityAdmin.GetFromJsonAsync<JsonElement>($"/v1/admin/dish-photos?cityId={other.CityId}", ct);
        photos.GetProperty("total").GetInt32().ShouldBe(0);
    }

    private sealed class CityScope(Guid cityId) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(cityId));
    }
}
