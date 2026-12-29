using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Finance.Infrastructure;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class FinanceSettingsTests(ApiStackFixture fixture) : IClassFixture<ApiStackFixture>
{
    private const string Route = "/v1/admin/settings/finance";

    [Fact]
    public async Task Finance_settings_require_global_access_risk_confirmation_and_current_replay_scope()
    {
        var ct = TestContext.Current.CancellationToken;
        using var anonymous = fixture.Api.CreateClient();
        using var guest = await anonymous.GetAsync(Route, ct);
        guest.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var guestWrite = await SaveAsync(anonymous, Ids.New(), Settings(Ids.New().ToString("N")), ct);
        guestWrite.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var (client, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fixture, ct, "payments.manage");
        using var identity = client;
        var scope = new AdminScope();
        var password = Ids.New().ToString("N");
        using var host = fixture.CreatePaymentApi(configureServices: services =>
        {
            services.AddSingleton<IAdminCityScope>(scope);
            services.AddSingleton<IAdminRiskConfirmation>(new Confirmation(password));
        });
        using var admin = host.Client();
        admin.DefaultRequestHeaders.Authorization = identity.DefaultRequestHeaders.Authorization;

        using var current = await admin.GetAsync(Route, ct);
        current.EnsureSuccessStatusCode();
        using var keyless = await admin.PutAsJsonAsync(Route, Settings(password), ct);
        keyless.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var incomplete = await SaveAsync(admin, Ids.New(),
            new { defaultCommissionRate = 12, debtWarnPercent = 80, reason = "Omit nullable settings", password }, ct);
        incomplete.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var settings = new
        {
            defaultCommissionRate = 18.25m,
            defaultDebtCap = 50L,
            debtWarnPercent = 75,
            ownCourierLimits = new { maxFee = 30_000, maxRadiusKm = 6 },
            courierFeeTiers = new[] { new { upToKm = (double?)4, fee = 800 }, new { upToKm = (double?)null, fee = 1500 } },
            reason = "Verify audited financial settings",
            password,
        };
        using var denied = await SaveAsync(admin, Ids.New(), settings with { password = Ids.New().ToString("N") }, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var invalid = await SaveAsync(admin, Ids.New(), settings with { courierFeeTiers = settings.courierFeeTiers.Reverse().ToArray() }, ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var key = Ids.New();
        using var saved = await SaveAsync(admin, key, settings, ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(ct));
        var body = await admin.GetFromJsonAsync<JsonElement>(Route, ct);
        body.GetProperty("defaultCommissionRate").GetDecimal().ShouldBe(settings.defaultCommissionRate);
        body.GetProperty("defaultDebtCap").GetInt64().ShouldBe(settings.defaultDebtCap);
        body.GetProperty("debtWarnPercent").GetInt32().ShouldBe(settings.debtWarnPercent);
        body.GetProperty("ownCourierLimits").GetProperty("maxFee").GetInt32().ShouldBe(settings.ownCourierLimits.maxFee);
        body.GetProperty("courierFeeTiers").GetArrayLength().ShouldBe(2);

        scope.CityId = Ids.New();
        using var cannotRead = await admin.GetAsync(Route, ct);
        cannotRead.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var cannotReplay = await SaveAsync(admin, key, settings, ct);
        cannotReplay.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Finance_settings_need_the_finance_permission()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fixture, ct, "orders.view");
        using var admin = client;

        using var read = await admin.GetAsync(Route, ct);
        read.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var write = await SaveAsync(admin, Ids.New(), Settings(Ids.New().ToString("N")), ct);
        write.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_replay_and_parallel_writers_leave_one_unbroken_audit_trail()
    {
        var ct = TestContext.Current.CancellationToken;
        using var session = await GlobalAdminAsync(ct);
        var before = await CountRevisionsAsync(ct);
        var key = Ids.New();
        var first = Settings(session.Password) with { DefaultCommissionRate = 11m };
        using var saved = await SaveAsync(session.Client, key, first, ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(ct));
        using var replayed = await SaveAsync(session.Client, key, first, ct);
        replayed.StatusCode.ShouldBe(HttpStatusCode.OK);

        var writes = await Task.WhenAll(Enumerable.Range(1, 4).Select(rate
            => SaveAsync(session.Client, Ids.New(), first with { DefaultCommissionRate = rate }, ct)));
        foreach (var write in writes)
        {
            write.StatusCode.ShouldBe(HttpStatusCode.OK, await write.Content.ReadAsStringAsync(ct));
            write.Dispose();
        }

        var rows = (await RevisionsAsync(ct))[before..];
        rows.Length.ShouldBe(5);
        rows.ShouldAllBe(row => !row.GetRawText().Contains(session.Password, StringComparison.Ordinal));
        rows[0].GetProperty("reason").GetString().ShouldBe("Verify the finance settings");
        for (var index = 1; index < rows.Length; index++)
        {
            Rate(rows[index], "before_json").ShouldBe(Rate(rows[index - 1], "after_json"));
        }
    }

    [Fact]
    public async Task The_commission_default_reaches_new_orders_only_and_a_restaurant_override_wins()
    {
        var ct = TestContext.Current.CancellationToken;
        var orders = new OrderingTestData(fixture);
        var data = await orders.CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        using var session = await GlobalAdminAsync(ct);
        var settings = Settings(session.Password);

        await SavedAsync(session, settings with { DefaultCommissionRate = 14.25m }, ct);
        var earlier = await PlacedAsync(data, ct);
        (await manager.GetFromJsonAsync<JsonElement>("/v1/r/me", ct)).GetProperty("commissionPercent").GetDecimal().ShouldBe(14.25m);

        await SavedAsync(session, settings with { DefaultCommissionRate = 9m }, ct);
        var later = await PlacedAsync(data, ct);
        await orders.Catalog.UpdateAsync(data.Restaurant.Id,
            restaurant => restaurant.SetFinanceOverrides(5.5m, null).IsSuccess.ShouldBeTrue(), ct);
        var overridden = await PlacedAsync(data, ct);

        (await CommissionOfAsync(earlier, ct)).ShouldBe(14.25m);
        (await CommissionOfAsync(later, ct)).ShouldBe(9m);
        (await CommissionOfAsync(overridden, ct)).ShouldBe(5.5m);
    }

    [Fact]
    public async Task Courier_tiers_price_only_dokoon_deliveries_by_distance()
    {
        var ct = TestContext.Current.CancellationToken;
        var orders = new OrderingTestData(fixture);
        var data = await orders.CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        using var session = await GlobalAdminAsync(ct);
        var settings = Settings(session.Password);
        var near = data.City.At(0.05, 0.06);
        var nearby = await OrderingTestData.AddressAsync(customer, (near.Lat, near.Lng), ct);
        var far = await OrderingTestData.AddressAsync(customer, (near.Lat + 0.03, near.Lng), ct);

        await SavedAsync(session, settings with { CourierFeeTiers = [new(1, 7_000), new(null, 33_000)] }, ct);
        (await QuotedFeeAsync(data, nearby, ct)).ShouldBe(7_000);
        (await QuotedFeeAsync(data, far, ct)).ShouldBe(33_000);
        var list = await customer.GetFromJsonAsync<JsonElement>(string.Create(CultureInfo.InvariantCulture,
            $"/v1/restaurants?sort=fee&lat={near.Lat + 0.03}&lng={near.Lng}"), ct);
        list.GetProperty("items").EnumerateArray().Single(card => card.GetProperty("id").GetGuid() == data.Restaurant.Id)
            .GetProperty("fee").GetInt64().ShouldBe(33_000);

        await orders.Catalog.UpdateAsync(data.Restaurant.Id, restaurant => restaurant.UpdateSettings(true, true, 30, 45, "own",
            ownCourierFee: 11_000, ownCourierRadiusKm: 6).IsSuccess.ShouldBeTrue(), ct);
        (await QuotedFeeAsync(data, far, ct)).ShouldBe(11_000);

        await orders.Catalog.UpdateAsync(data.Restaurant.Id,
            restaurant => restaurant.UpdateSettings(true, true, 30, 45, "loghmechi").IsSuccess.ShouldBeTrue(), ct);
        await SavedAsync(session, settings with { CourierFeeTiers = [] }, ct);
        (await QuotedFeeAsync(data, far, ct)).ShouldBe(20_000);
    }

    [Fact]
    public async Task The_fee_sort_follows_the_distance_tiers()
    {
        var ct = TestContext.Current.CancellationToken;
        var catalog = new OrderingTestData(fixture).Catalog;
        var city = await catalog.CityAsync(ct);
        var origin = city.At(0.05, 0.05);
        var far = await catalog.RestaurantAsync(city, ct, name: "Far kitchen", dLat: 0.085, dLng: 0.05,
            configure: row => row.SetCommercialTerms(1_000, 0));
        var near = await catalog.RestaurantAsync(city, ct, name: "Near kitchen", dLat: 0.051, dLng: 0.05,
            configure: row => row.SetCommercialTerms(90_000, 0));
        var middle = await catalog.RestaurantAsync(city, ct, name: "Middle kitchen", dLat: 0.07, dLng: 0.05,
            configure: row => row.SetCommercialTerms(50_000, 0));
        using var session = await GlobalAdminAsync(ct);
        await SavedAsync(session, Settings(session.Password) with
        {
            CourierFeeTiers = [new(1, 5_000), new(3, 15_000), new(null, 40_000)],
        }, ct);
        using var customer = fixture.Api.Client();

        var ids = new List<Guid>();
        string? cursor = null;
        do
        {
            var page = await customer.GetFromJsonAsync<JsonElement>(string.Create(CultureInfo.InvariantCulture,
                $"/v1/restaurants?sort=fee&limit=1&lat={origin.Lat}&lng={origin.Lng}{(cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor))}"), ct);
            ids.AddRange(page.GetProperty("items").EnumerateArray().Select(card => card.GetProperty("id").GetGuid()));
            cursor = page.TryGetProperty("nextCursor", out var next) ? next.GetString() : null;
        }
        while (cursor is not null && ids.Count < 10);

        ids.ShouldBe([near.Id, middle.Id, far.Id]);
    }

    [Fact]
    public async Task Own_courier_limits_bound_what_a_restaurant_may_save()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fixture).CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        using var session = await GlobalAdminAsync(ct);
        await SavedAsync(session, Settings(session.Password) with { OwnCourierLimits = new(20_000, 5) }, ct);
        var body = new
        {
            allowCash = true,
            allowExtras = true,
            etaMin = 25,
            etaMax = 40,
            deliveryProvider = "RESTAURANT",
            ownCourierFee = 20_000,
            ownCourierRadiusKm = 5d
        };

        using var costly = await manager.PutAsJsonAsync("/v1/r/settings", body with { ownCourierFee = 20_001 }, ct);
        var problem = await OrderingTestData.ErrorAsync(costly, HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED", ct);
        problem.GetProperty("details").GetProperty("fields").TryGetProperty("ownCourierFee", out _).ShouldBeTrue();
        using var wide = await manager.PutAsJsonAsync("/v1/r/settings", body with { ownCourierRadiusKm = 5.1 }, ct);
        wide.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var saved = await manager.PutAsJsonAsync("/v1/r/settings", body, ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(ct));
        var limits = (await manager.GetFromJsonAsync<JsonElement>("/v1/r/settings", ct)).GetProperty("ownCourierLimits");
        limits.GetProperty("maxFee").GetInt64().ShouldBe(20_000);
        limits.GetProperty("maxRadiusKm").GetDouble().ShouldBe(5);
    }

    [Fact]
    public async Task The_debt_cap_and_warning_percent_drive_the_debt_levels()
    {
        var ct = TestContext.Current.CancellationToken;
        var city = Ids.New();
        using var session = await GlobalAdminAsync(ct);
        var warned = await DebtorAsync(city, 850, ct);
        var capped = await DebtorAsync(city, 1_000, ct);
        var fine = await DebtorAsync(city, 799, ct);
        var overridden = await new OrderingTestData(fixture).Catalog.RestaurantAsync(
            await new OrderingTestData(fixture).Catalog.CityAsync(ct), ct,
            configure: restaurant => restaurant.SetFinanceOverrides(null, 5_000).IsSuccess.ShouldBeTrue());
        await DebtorAsync(city, 1_200, ct, overridden.Id);
        await SavedAsync(session, Settings(session.Password) with { DefaultDebtCap = 1_000, DebtWarnPercent = 80 }, ct);

        (await DebtsAsync(session.Client, city, "any", ct)).Select(row => row.GetProperty("restaurantId").GetGuid())
            .ShouldBe([overridden.Id, capped, warned, fine]);
        var warnings = await DebtsAsync(session.Client, city, "warn", ct);
        warnings.ShouldHaveSingleItem().GetProperty("restaurantId").GetGuid().ShouldBe(warned);
        warnings[0].GetProperty("level").GetString().ShouldBe("warn");
        warnings[0].GetProperty("cap").GetInt64().ShouldBe(1_000);
        var atCap = await DebtsAsync(session.Client, city, "capped", ct);
        atCap.ShouldHaveSingleItem().GetProperty("restaurantId").GetGuid().ShouldBe(capped);
        atCap[0].GetProperty("cashDisabled").GetBoolean().ShouldBeTrue();

        await SavedAsync(session, Settings(session.Password) with { DefaultDebtCap = null }, ct);
        (await DebtsAsync(session.Client, city, "capped", ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_lower_debt_cap_removes_cash_from_the_next_quote()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fixture).CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        using var session = await GlobalAdminAsync(ct);

        await SavedAsync(session, Settings(session.Password) with { DefaultDebtCap = null }, ct);
        (await PayMethodsAsync(data, ct)).ShouldContain("cash");
        await SavedAsync(session, Settings(session.Password) with { DefaultDebtCap = 0 }, ct);
        (await PayMethodsAsync(data, ct)).ShouldNotContain("cash");
    }

    private static SettingsBody Settings(string password)
        => new(12m, null, 80, null, [], "  Verify the finance settings  ", password);

    private async Task<GlobalAdmin> GlobalAdminAsync(CancellationToken ct)
    {
        var (client, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fixture, ct, "payments.manage");
        using var identity = client;
        var password = Ids.New().ToString("N");
        var host = fixture.CreatePaymentApi(configureServices: services =>
        {
            services.AddSingleton<IAdminCityScope>(new AdminScope());
            services.AddSingleton<IAdminRiskConfirmation>(new Confirmation(password));
        });
        var admin = host.Client();
        admin.DefaultRequestHeaders.Authorization = identity.DefaultRequestHeaders.Authorization;
        return new GlobalAdmin(host, admin, password);
    }

    private static async Task SavedAsync(GlobalAdmin session, SettingsBody settings, CancellationToken ct)
    {
        using var saved = await SaveAsync(session.Client, Ids.New(), settings, ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(ct));
    }

    private static async Task<Guid> PlacedAsync(CheckoutFixture data, CancellationToken ct)
    {
        using var placed = await OrderingTestData.PlaceAsync(data.Customer, data.Draft(), ct);
        placed.StatusCode.ShouldBe(HttpStatusCode.Created, await placed.Content.ReadAsStringAsync(ct));
        return (await OrderingTestData.JsonAsync(placed, ct)).GetProperty("order").GetProperty("id").GetGuid();
    }

    private async Task<decimal> CommissionOfAsync(Guid orderId, CancellationToken ct)
    {
        await using var scope = fixture.Api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Orders.AsNoTracking()
            .Where(order => order.Id == orderId).Select(order => order.CommissionPercent).SingleAsync(ct);
    }

    private static async Task<JsonElement> QuoteAsync(CheckoutFixture data, Guid? address, CancellationToken ct)
    {
        using var quote = await data.Customer.PostAsJsonAsync(OrderingTestData.QuotePath, data.Draft(address), ct);
        quote.StatusCode.ShouldBe(HttpStatusCode.OK, await quote.Content.ReadAsStringAsync(ct));
        return await OrderingTestData.JsonAsync(quote, ct);
    }

    private static async Task<long> QuotedFeeAsync(CheckoutFixture data, Guid address, CancellationToken ct)
        => (await QuoteAsync(data, address, ct)).GetProperty("deliveryFee").GetInt64();

    private static async Task<string?[]> PayMethodsAsync(CheckoutFixture data, CancellationToken ct)
        => (await QuoteAsync(data, null, ct)).GetProperty("payMethods").EnumerateArray().Select(item => item.GetString()).ToArray();

    private async Task<Guid> DebtorAsync(Guid city, long debt, CancellationToken ct, Guid? restaurant = null)
    {
        var id = restaurant ?? Ids.New();
        await using var scope = fixture.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FinanceDbContext>();
        db.Statements.Add(FrozenRestaurantStatement.Freeze(id, city, "Debt fixture", Ids.New(), DateTimeOffset.UtcNow,
            "Fixture statement", [], debt));
        await db.SaveChangesAsync(ct);
        return id;
    }

    private static async Task<JsonElement[]> DebtsAsync(HttpClient admin, Guid city, string level, CancellationToken ct)
    {
        using var response = await admin.GetAsync($"/v1/admin/restaurant-debts?cityId={city}&level={level}", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(ct));
        var body = await OrderingTestData.JsonAsync(response, ct);
        var items = body.GetProperty("items").EnumerateArray().ToArray();
        body.GetProperty("total").GetInt32().ShouldBe(items.Length);
        return items;
    }

    private async Task<JsonElement[]> RevisionsAsync(CancellationToken ct)
    {
        await using var scope = fixture.Api.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<FinanceDbContext>().Database.SqlQueryRaw<string>("""
            SELECT row_to_json(revision)::text AS "Value" FROM finance.settings_revisions AS revision
            WHERE section = 'finance' ORDER BY id
            """).ToArrayAsync(ct);
        return rows.Select(row => JsonSerializer.Deserialize<JsonElement>(row)).ToArray();
    }

    private async Task<int> CountRevisionsAsync(CancellationToken ct) => (await RevisionsAsync(ct)).Length;

    private static decimal Rate(JsonElement revision, string side)
        => revision.GetProperty(side).GetProperty("defaultCommissionRate").GetDecimal();

    private static async Task<HttpResponseMessage> SaveAsync(HttpClient admin, Guid key, object settings, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, Route) { Content = JsonContent.Create(settings) };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await admin.SendAsync(request, ct);
    }

    private sealed record Tier(double? UpToKm, long Fee);

    private sealed record Limits(long MaxFee, double MaxRadiusKm);

    private sealed record SettingsBody(decimal DefaultCommissionRate, long? DefaultDebtCap, int DebtWarnPercent,
        Limits? OwnCourierLimits, Tier[] CourierFeeTiers, string Reason, string Password);

    private sealed record GlobalAdmin(IDisposable Host, HttpClient Client, string Password) : IDisposable
    {
        public void Dispose()
        {
            Client.Dispose();
            Host.Dispose();
        }
    }

    private sealed class AdminScope : IAdminCityScope
    {
        public Guid? CityId { get; set; }

        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(CityId));
    }

    private sealed class Confirmation(string expected) : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
            => Task.FromResult(password == expected ? Result.Success() : Result.Failure(AdminActionErrors.InvalidPassword));
    }
}
