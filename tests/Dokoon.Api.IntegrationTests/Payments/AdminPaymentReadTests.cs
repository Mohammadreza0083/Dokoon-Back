using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class AdminPaymentReadTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Path = "/v1/admin/payments";

    [Fact]
    public async Task Unscoped_orphan_is_visible_only_to_global_admin_and_card_is_masked_in_both_projections()
    {
        const string card = "1234567890123456";
        var ct = TestContext.Current.CancellationToken;
        var now = TimeProvider.System.GetUtcNow();
        var payment = Payment.Initiate(Ids.New(), Ids.New(), 100_000, "zibal", now.AddMinutes(15), now);
        payment.Attach(Ids.New().ToString("N"));
        payment.Succeed(new GatewayVerification(true, 1_000_000L, "FIXTURE-REF", card), now).IsSuccess.ShouldBeTrue();
        payment.ClearDomainEvents();
        var refund = Refund.Request(payment.Id, payment.OrderId!.Value, 25_000, "pickup_fee", now);
        refund.RequireManual(now);
        await using (var db = PaymentsDbContext.Create(fx.AppConnection))
        {
            db.Payments.Add(payment);
            db.Refunds.Add(refund);
            await db.SaveChangesAsync(ct);
        }

        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "payments.manage");
        using var original = admin;
        await using var globalApp = WithScope(null);
        using var global = AdminClient(globalApp, original);
        var page = await global.GetFromJsonAsync<JsonElement>($"{Path}?q=FIXTURE-REF&mismatch=ANY&pageSize=1", ct);
        page.GetProperty("total").GetInt32().ShouldBe(1);
        var item = page.GetProperty("items")[0];
        item.GetProperty("id").GetGuid().ShouldBe(payment.Id);
        item.GetProperty("orderId").ValueKind.ShouldBe(JsonValueKind.Null);
        item.GetProperty("state").GetString().ShouldBe("REFUND_PENDING");
        item.GetProperty("mismatch").GetProperty("type").GetString().ShouldBe("CHARGED_WITHOUT_ORDER");
        item.GetProperty("cardMasked").GetString().ShouldBe("******3456");
        page.GetRawText().ShouldNotContain(card);
        var detail = await global.GetFromJsonAsync<JsonElement>($"{Path}/{payment.Id}", ct);
        detail.GetProperty("refunds")[0].GetProperty("amount").GetInt64().ShouldBe(25_000);
        detail.GetProperty("refundableAmount").GetInt64().ShouldBe(75_000);
        detail.GetProperty("trail").GetArrayLength().ShouldBeGreaterThan(1);
        detail.GetRawText().ShouldNotContain(card);

        await using var cityApp = WithScope(Ids.New());
        using var city = AdminClient(cityApp, original);
        using var denied = await city.GetAsync($"{Path}/{payment.Id}", ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var cityPage = await city.GetFromJsonAsync<JsonElement>($"{Path}?q=FIXTURE-REF&mismatch=ANY", ct);
        cityPage.GetProperty("total").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Cash_rows_come_from_ordering_and_city_scope_overrides_the_query()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Placed, TimeProvider.System.GetUtcNow(), ct,
            publishEvents: false);
        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "payments.manage");
        using var original = admin;
        await using var app = WithScope(data.City.CityId);
        using var client = AdminClient(app, original);
        var localizedNumber = new string(order.Number.Select(digit => (char)('\u06f0' + digit - '0')).ToArray());
        var list = await client.GetFromJsonAsync<JsonElement>(
            $"{Path}?view=CASH&cityId={Ids.New()}&q={Uri.EscapeDataString(localizedNumber)}", ct);
        list.GetProperty("total").GetInt32().ShouldBe(1);
        var row = list.GetProperty("items")[0];
        row.GetProperty("id").GetGuid().ShouldBe(order.Id);
        row.GetProperty("state").GetString().ShouldBe("CASH");
        row.GetProperty("amount").GetInt64().ShouldBe(order.Total);
        var detail = await client.GetFromJsonAsync<JsonElement>($"{Path}/{order.Id}", ct);
        detail.GetProperty("gatewayRef").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Debt_payment_does_not_look_like_orphan_or_offer_refunds()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = TimeProvider.System.GetUtcNow();
        var restaurant = Ids.New();
        var payment = Payment.InitiateDebt(restaurant, Ids.New(), 100_000, "zibal", "restaurant-web", now.AddMinutes(15), now);
        payment.Attach(Ids.New().ToString("N"));
        payment.Succeed(new GatewayVerification(true, 1_000_000L, "DEBT-FIXTURE-REF", null), now).IsSuccess.ShouldBeTrue();
        payment.ClearDomainEvents();
        await using (var db = PaymentsDbContext.Create(fx.AppConnection))
        {
            db.Payments.Add(payment);
            await db.SaveChangesAsync(ct);
        }

        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "payments.manage");
        using var original = admin;
        await using var globalApp = WithScope(null);
        using var global = AdminClient(globalApp, original);
        var detail = await global.GetFromJsonAsync<JsonElement>($"{Path}/{payment.Id}", ct);
        detail.GetProperty("purpose").GetString().ShouldBe("restaurant_debt");
        detail.GetProperty("restaurantId").GetGuid().ShouldBe(restaurant);
        detail.GetProperty("orderId").ValueKind.ShouldBe(JsonValueKind.Null);
        detail.GetProperty("mismatch").ValueKind.ShouldBe(JsonValueKind.Null);
        detail.GetProperty("refundableAmount").GetInt64().ShouldBe(0);
        detail.GetProperty("actions").EnumerateArray().Any(action => action.GetString() == "REFUND").ShouldBeFalse();
        await using var cityApp = WithScope(Ids.New());
        using var city = AdminClient(cityApp, original);
        using var denied = await city.GetAsync($"{Path}/{payment.Id}", ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private WebApplicationFactory<Program> WithScope(Guid? cityId)
        => fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IAdminCityScope>(new AdminScope(cityId))));

    private static HttpClient AdminClient(WebApplicationFactory<Program> app, HttpClient original)
    {
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        return client;
    }

    private sealed class AdminScope(Guid? cityId) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(cityId));
    }
}
