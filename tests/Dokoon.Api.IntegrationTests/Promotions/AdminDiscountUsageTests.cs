using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.Modules.Promotions.Domain.Promos;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Promotions;

public sealed class AdminDiscountUsageTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Campaign_report_masks_the_account_phone_and_scopes_orders_before_count_and_paging()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var discounts = new PromotionTestData(fx);
        var code = "USE" + Ids.New().ToString("N")[^12..].ToUpperInvariant();
        var id = await discounts.PromoAsync(code, Ct, total: 10, cities: [checkout.City.CityId]);
        using var placed = await OrderingTestData.PlaceAsync(customer, checkout.Draft(promoCode: code), Ct);
        placed.StatusCode.ShouldBe(HttpStatusCode.Created);
        var real = (await OrderingTestData.JsonAsync(placed, Ct)).GetProperty("order");
        var orderId = real.GetProperty("id").GetGuid();
        var orderNumber = real.GetProperty("number").GetString();

        var otherCity = Ids.New();
        var otherCode = await discounts.PromoAsync(code + "X", Ct, total: 10, cities: [otherCity]);
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var now = clock.GetUtcNow().AddMinutes(1);
        var outside = Snapshot(checkout, id, code, otherCity, now);
        var canceled = Snapshot(checkout, id, code, checkout.City.CityId, now.AddMinutes(1));
        canceled.CancelByCustomer("customer-cancel", null, now.AddMinutes(2)).IsSuccess.ShouldBeTrue();
        canceled.ClearDomainEvents();
        var orders = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        orders.Orders.AddRange(outside, canceled);
        await orders.SaveChangesAsync(Ct);

        await using var history = discounts.Db();
        history.PromoReservations.AddRange(
            PromoReservation.Create(id, checkout.CustomerId, outside.Id, 30_000, now),
            PromoReservation.Create(id, checkout.CustomerId, canceled.Id, 30_000, now.AddMinutes(1)),
            PromoReservation.Create(id, checkout.CustomerId, Ids.New(), 30_000, now.AddMinutes(3)));
        await history.SaveChangesAsync(Ct);

        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, "campaigns.manage");
        using var audience = admin;
        using var cityHost = fx.CreatePaymentApi(configureServices: services => services.AddSingleton<IAdminCityScope>(new AssignedCity(checkout.City.CityId)));
        using var cityClient = cityHost.Client();
        cityClient.DefaultRequestHeaders.Authorization = audience.DefaultRequestHeaders.Authorization;
        var cityPage = await cityClient.GetFromJsonAsync<JsonElement>($"/v1/admin/discount-codes/{id}/usage?pageSize=1", Ct);
        cityPage.GetProperty("total").GetInt32().ShouldBe(1);
        var item = cityPage.GetProperty("items")[0];
        item.GetProperty("orderId").GetGuid().ShouldBe(orderId);
        item.GetProperty("orderNumber").GetString().ShouldBe(orderNumber);
        item.GetProperty("amount").GetInt64().ShouldBe(30_000);
        item.GetProperty("customerMasked").GetString().ShouldBe(checkout.Phone[..4] + "***" + checkout.Phone[^4..]);
        cityPage.GetRawText().ShouldNotContain(checkout.Phone);
        using var forbiddenCode = await cityClient.GetAsync($"/v1/admin/discount-codes/{otherCode}/usage", Ct);
        forbiddenCode.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using var globalHost = fx.CreatePaymentApi(configureServices: services => services.AddSingleton<IAdminCityScope>(new AssignedCity(null)));
        using var globalClient = globalHost.Client();
        globalClient.DefaultRequestHeaders.Authorization = audience.DefaultRequestHeaders.Authorization;
        var newest = await globalClient.GetFromJsonAsync<JsonElement>($"/v1/admin/discount-codes/{id}/usage?pageSize=1", Ct);
        newest.GetProperty("total").GetInt32().ShouldBe(2);
        newest.GetProperty("items")[0].GetProperty("orderId").GetGuid().ShouldBe(outside.Id);
        var next = await globalClient.GetFromJsonAsync<JsonElement>($"/v1/admin/discount-codes/{id}/usage?page=2&pageSize=1", Ct);
        next.GetProperty("items")[0].GetProperty("orderId").GetGuid().ShouldBe(orderId);
    }

    private static Order Snapshot(CheckoutFixture checkout, Guid promo, string code, Guid city, DateTimeOffset at)
    {
        var restaurantLocation = checkout.Restaurant.Location;
        var address = new OrderAddress(checkout.AddressId, "Test address", "Test street", null, null, restaurantLocation, city);
        var placement = new OrderPlacement("U" + Ids.New().ToString("N")[^12..], checkout.CustomerId, checkout.Restaurant.Id,
            checkout.Restaurant.Name, restaurantLocation, 12, address, "Recipient", OrderingTestData.RecipientPhone, "other",
            [new OrderLine(checkout.FoodId, "Pizza", 1, 100_000, 100_000, [])], 100_000, 20_000, 30_000, 90_000,
            20, 40, null, at, at.AddMinutes(4), PromoId: promo, PromoCode: code);
        var order = Order.Place(placement);
        order.ClearDomainEvents();
        return order;
    }

    private sealed class AssignedCity(Guid? city) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(city));
    }
}
