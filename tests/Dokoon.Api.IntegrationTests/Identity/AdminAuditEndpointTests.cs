using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Identity;

public sealed class AdminAuditEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string AuditPath = "/v1/admin/audit";

    [Fact]
    public async Task Super_reads_Tehran_day_and_actor_aliases_and_filters_without_exposing_old_details()
    {
        var (signedIn, adminId) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, AdminPermissions.AuditView);
        using var session = signedIn;
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var phone = await db.AdminUsers.Where(admin => admin.Id == adminId).Select(admin => admin.Phone).SingleAsync(Ct);
        var alias = await db.Users.Where(user => user.Phone == phone).Select(user => user.Id).SingleAsync(Ct);
        var firstTehranMidnight = new DateTimeOffset(2026, 12, 9, 20, 30, 0, TimeSpan.Zero);
        var safeTarget = Ids.New();
        var older = AuditEntry.Record(alias, "order.canceled", "order", safeTarget.ToString(), "legacy-private-text", firstTehranMidnight);
        var latest = AuditEntry.Record(adminId, "order.canceled", null, phone, "legacy-private-text", firstTehranMidnight.AddDays(1).AddTicks(-10));
        db.AuditEntries.AddRange(older, latest,
            AuditEntry.Record(alias, "order.canceled", null, null, null, firstTehranMidnight.AddTicks(-10)),
            AuditEntry.Record(adminId, "order.canceled", null, null, null, firstTehranMidnight.AddDays(1)));
        await db.SaveChangesAsync(Ct);

        using var host = fx.CreatePaymentApi(configureServices: services => services.AddSingleton<IAdminCityScope>(new Scope(null)));
        using var client = host.Client();
        client.DefaultRequestHeaders.Authorization = session.DefaultRequestHeaders.Authorization;
        using var response = await client.GetAsync($"{AuditPath}?actor={adminId}&action=ORDER_CANCELED&from=2026-12-10&to=2026-12-10&pageSize=1", Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var contents = await response.Content.ReadAsStringAsync(Ct);
        contents.ShouldNotContain(phone);
        contents.ShouldNotContain("legacy-private-text");
        var page = JsonSerializer.Deserialize<JsonElement>(contents);
        page.GetProperty("total").GetInt32().ShouldBe(2);
        var item = page.GetProperty("items")[0];
        item.GetProperty("id").GetGuid().ShouldBe(latest.Id);
        item.GetProperty("actor").GetProperty("id").GetGuid().ShouldBe(adminId);
        item.GetProperty("ip").GetString().ShouldBeEmpty();

        var facets = await client.GetFromJsonAsync<JsonElement>($"{AuditPath}/facets", Ct);
        facets.GetProperty("actors").EnumerateArray().Count(actor => actor.GetProperty("id").GetString() == adminId.ToString()).ShouldBe(1);
        facets.GetProperty("actions").EnumerateArray().Any(action => action.GetProperty("code").GetString() == "ORDER_CANCELED").ShouldBeTrue();
        using var reversed = await client.GetAsync($"{AuditPath}?from=2026-12-11&to=2026-12-10", Ct);
        reversed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var export = await client.GetFromJsonAsync<JsonElement>(
            $"/v1/admin/exports/audit?filters%5Bactor%5D={adminId}&filters%5Baction%5D=ORDER_CANCELED&filters%5Bfrom%5D=2026-12-10&filters%5Bto%5D=2026-12-10", Ct);
        export.GetProperty("rows").GetArrayLength().ShouldBe(2);
        export.GetProperty("truncated").GetBoolean().ShouldBeFalse();
        var served = await db.AuditEntries.AsNoTracking()
            .Where(row => row.ActorId == adminId && row.Action == "export.served").SingleAsync(Ct);
        served.TargetId.ShouldBe("audit");
    }

    [Fact]
    public async Task Unknown_export_lists_are_not_found_and_finance_exports_need_the_finance_permission()
    {
        var (signedIn, adminId) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, AdminPermissions.OrdersView);
        using var session = signedIn;
        using var host = fx.CreatePaymentApi(configureServices: services => services.AddSingleton<IAdminCityScope>(new Scope(Ids.New())));
        using var client = host.Client();
        using var anonymous = await client.GetAsync("/v1/admin/exports/restaurants", Ct);
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization = session.DefaultRequestHeaders.Authorization;

        foreach (var list in new[] { "restaurants", "customers", "NOT-A-KEY" })
        {
            using var unknown = await client.GetAsync($"/v1/admin/exports/{list}", Ct);
            unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await unknown.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("NOT_FOUND");
        }

        foreach (var list in new[] { "commission", "settlements-restaurant", "settlements-courier" })
        {
            using var denied = await client.GetAsync($"/v1/admin/exports/{list}", Ct);
            denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using var orders = await client.GetAsync("/v1/admin/exports/orders", Ct);
        orders.StatusCode.ShouldBe(HttpStatusCode.OK);
        await using var db = IdentityDbContext.Create(fx.AppConnection);
        (await db.AuditEntries.AsNoTracking().AnyAsync(row => row.ActorId == adminId && row.Action == "export.served", Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task City_admin_cannot_read_audit_and_records_only_own_city_idempotently()
    {
        var (signedIn, adminId) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, AdminPermissions.AuditView, AdminPermissions.OrdersView);
        using var session = signedIn;
        var assignedCity = Ids.New();
        var otherCity = Ids.New();
        using var host = fx.CreatePaymentApi(configureServices: services => services.AddSingleton<IAdminCityScope>(new Scope(assignedCity)));
        using var client = host.Client();
        client.DefaultRequestHeaders.Authorization = session.DefaultRequestHeaders.Authorization;

        using var list = await client.GetAsync(AuditPath, Ct);
        list.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var facets = await client.GetAsync($"{AuditPath}/facets", Ct);
        facets.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var export = await client.GetAsync("/v1/admin/exports/audit", Ct);
        export.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var wrong = await SendExportAsync(client, Ids.New(), "audit", otherCity);
        wrong.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var key = Ids.New();
        using var first = await SendExportAsync(client, key, "orders", otherCity);
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var retry = await SendExportAsync(client, key, "orders", otherCity);
        retry.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        retry.Headers.GetValues("Idempotent-Replayed").ShouldHaveSingleItem().ShouldBe("true");

        await using var db = IdentityDbContext.Create(fx.AppConnection);
        var recorded = await db.AuditEntries.AsNoTracking().Where(row => row.ActorId == adminId && row.TargetType == "list").SingleAsync(Ct);
        recorded.TargetId.ShouldBe("orders");
        recorded.Details.ShouldNotBeNull().ShouldContain(assignedCity.ToString());
        recorded.Details.ShouldNotContain(otherCity.ToString());
        recorded.Details.ShouldNotContain("private-filter-value");
    }

    private static async Task<HttpResponseMessage> SendExportAsync(HttpClient client, Guid key, string list, Guid city)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{AuditPath}/exports")
        {
            Content = JsonContent.Create(new { list, cityId = city, rows = 2, filters = new { q = "private-filter-value" } }),
        };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request, Ct);
    }

    private sealed class Scope(Guid? city) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(city));
    }
}
