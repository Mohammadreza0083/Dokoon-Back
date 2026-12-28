using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Catalog;

public sealed class AdminFinanceOverrideTests(ApiStackFixture fixture) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Only_super_can_page_restaurants_with_persisted_overrides()
    {
        var ct = TestContext.Current.CancellationToken;
        var catalog = new CatalogTestData(fixture);
        var city = await catalog.CityAsync(ct);
        var commission = await catalog.RestaurantAsync(city, ct, "Override Alpha",
            configure: restaurant => restaurant.SetFinanceOverrides(9.5m, null).IsSuccess.ShouldBeTrue());
        await catalog.RestaurantAsync(city, ct, "Override Beta",
            configure: restaurant => restaurant.SetFinanceOverrides(null, 2_000_000).IsSuccess.ShouldBeTrue());
        await catalog.RestaurantAsync(city, ct, "Override Default");
        var (signedIn, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fixture, ct, "payments.manage");
        using var original = signedIn;

        var assignment = new Assignment(city.CityId);
        await using var api = fixture.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IAdminCityScope>(assignment)));
        using var client = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;

        const string route = "/v1/admin/finance-overrides?q=Override&pageSize=1";
        using var denied = await client.GetAsync(route, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        assignment.CityId = null;
        using var body = await client.GetFromJsonAsync<JsonDocument>(route, ct);
        body.ShouldNotBeNull();
        body.RootElement.GetProperty("total").GetInt32().ShouldBe(2);
        var first = body.RootElement.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        first.GetProperty("restaurantId").GetGuid().ShouldBe(commission.Id);
        first.GetProperty("cityId").GetGuid().ShouldBe(city.CityId);
        first.GetProperty("commissionRate").GetDecimal().ShouldBe(9.5m);
        first.GetProperty("debtCap").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private sealed class Assignment(Guid cityId) : IAdminCityScope
    {
        public Guid? CityId { get; set; } = cityId;

        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(CityId));
    }
}
