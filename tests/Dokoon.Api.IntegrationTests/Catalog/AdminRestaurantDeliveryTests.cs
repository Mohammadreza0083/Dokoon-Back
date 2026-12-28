using System.Net;
using System.Net.Http.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Application.Admin;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Catalog;

public sealed class AdminRestaurantDeliveryTests(ApiStackFixture fixture) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Delivery_settings_require_admin_authentication()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = fixture.Api.CreateClient();
        var path = $"/v1/admin/restaurants/{Ids.New()}/delivery";
        using var read = await client.GetAsync(path, ct);
        read.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var save = await client.PutAsJsonAsync(path, new { deliveryProvider = "LOGHMECHI" }, ct);
        save.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Settings_are_confirmed_scoped_and_audited_without_changing_an_existing_order()
    {
        var data = await new OrderingTestData(fixture).CheckoutAsync(Ct);
        using var customer = data.Customer;
        using var restaurantPanel = data.Manager;
        using var order = await OrderingTestData.PlaceAsync(customer, data.Draft(), Ct);
        order.StatusCode.ShouldBe(HttpStatusCode.Created);
        var placedOrderId = (await OrderingTestData.JsonAsync(order, Ct)).GetProperty("order").GetProperty("id").GetGuid();

        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fixture, Ct, RestaurantAdminPolicy.Partners);
        using var signedIn = admin;
        var assigned = new AssignedCity(data.Restaurant.CityId);
        var password = Ids.New().ToString("N");
        await using var api = fixture.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAdminCityScope>(assigned);
            services.AddSingleton<IAdminRiskConfirmation>(new Confirmation(password));
        }));
        using var client = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = signedIn.DefaultRequestHeaders.Authorization;
        var route = $"/v1/admin/restaurants/{data.Restaurant.Id}/delivery";

        using var initial = await client.GetAsync(route, Ct);
        initial.StatusCode.ShouldBe(HttpStatusCode.OK);
        var before = await OrderingTestData.JsonAsync(initial, Ct);
        before.GetProperty("deliveryProvider").GetString().ShouldBe("LOGHMECHI");
        before.GetProperty("history").GetArrayLength().ShouldBe(0);

        var fields = new
        {
            deliveryProvider = "RESTAURANT",
            ownCourierFee = 12_000,
            ownCourierRadiusKm = 4.5,
            reason = "  Use the restaurant courier  ",
            password
        };
        using var invalid = await WriteAsync(client, route, Ids.New(), new { deliveryProvider = "RESTAURANT", fields.reason, password });
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var wrongPassword = await WriteAsync(client, route, Ids.New(), fields with { password = Ids.New().ToString("N") });
        wrongPassword.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var key = Ids.New();
        using var change = await WriteAsync(client, route, key, fields);
        change.StatusCode.ShouldBe(HttpStatusCode.OK, await change.Content.ReadAsStringAsync(Ct));
        var updated = await OrderingTestData.JsonAsync(change, Ct);
        updated.GetProperty("deliveryProvider").GetString().ShouldBe("RESTAURANT");
        updated.GetProperty("ownCourierFee").GetInt32().ShouldBe(12_000);
        var revision = updated.GetProperty("history").EnumerateArray().ShouldHaveSingleItem();
        revision.GetProperty("before").GetProperty("deliveryProvider").GetString().ShouldBe("LOGHMECHI");
        revision.GetProperty("after").GetProperty("deliveryProvider").GetString().ShouldBe("RESTAURANT");
        revision.GetProperty("reason").GetString().ShouldBe("Use the restaurant courier");
        revision.GetProperty("actor").GetProperty("id").GetGuid().ShouldNotBe(Guid.Empty);
        using var replay = await WriteAsync(client, route, key, fields);
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        var repeated = await OrderingTestData.JsonAsync(replay, Ct);
        repeated.GetProperty("history").EnumerateArray().ShouldHaveSingleItem().GetProperty("id").GetGuid()
            .ShouldBe(revision.GetProperty("id").GetGuid());

        await using (var scope = fixture.Api.Services.CreateAsyncScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<IRestaurantCatalog>();
            var shelf = await catalog.GetForCheckoutAsync(data.Restaurant.Id, Ct);
            shelf.ShouldNotBeNull();
            shelf.CourierForDelivery.ShouldBe(Order.CourierOwn);
            shelf.DeliveryFee.ShouldBe(12_000L);
            shelf.DeliveryRadiusKm.ShouldBe(4.5);
            var orders = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            (await orders.Orders.AsNoTracking().SingleAsync(row => row.Id == placedOrderId, Ct)).CourierMode.ShouldBe(Order.CourierLoghmechi);
        }

        using var managerChanged = await restaurantPanel.PutAsJsonAsync("/v1/r/settings", new
        {
            allowCash = true,
            allowExtras = true,
            etaMin = 30,
            etaMax = 45,
            deliveryProvider = "LOGHMECHI",
        }, Ct);
        managerChanged.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var latest = await client.GetAsync(route, Ct);
        latest.StatusCode.ShouldBe(HttpStatusCode.OK);
        var end = await OrderingTestData.JsonAsync(latest, Ct);
        var history = end.GetProperty("history").EnumerateArray().ToArray();
        history.Length.ShouldBe(2);
        history[0].GetProperty("actor").GetProperty("id").GetGuid().ShouldBe(data.Restaurant.ManagerUserId);
        history[0].GetProperty("after").GetProperty("deliveryProvider").GetString().ShouldBe("LOGHMECHI");

        assigned.City = Ids.New();
        using var outside = await client.GetAsync(route, Ct);
        outside.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var outsideReplay = await WriteAsync(client, route, key, fields);
        outsideReplay.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static async Task<HttpResponseMessage> WriteAsync(HttpClient client, string route, Guid key, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, route) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request, Ct);
    }

    private sealed class AssignedCity(Guid city) : IAdminCityScope
    {
        public Guid City { get; set; } = city;

        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(City));
    }

    private sealed class Confirmation(string expected) : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
            => Task.FromResult(password == expected ? Result.Success() : Result.Failure(AdminActionErrors.InvalidPassword));
    }
}
