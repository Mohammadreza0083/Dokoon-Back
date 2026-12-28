using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests;

public sealed class GeoAdminCitySettingsTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Path = "/v1/admin/city-settings";
    private const string ValidPassword = "test-confirmation";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Super_creates_an_inactive_city_and_activates_its_saved_circle_and_hours()
    {
        var (signedIn, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, "zones.manage");
        using var admin = signedIn;
        using var host = fx.CreatePaymentApi(configureServices: services =>
        {
            services.AddSingleton<IAdminCityScope>(new AssignedCity(null));
            services.AddSingleton<IAdminRiskConfirmation>(new Confirm());
        });
        using var client = host.Client();
        client.DefaultRequestHeaders.Authorization = admin.DefaultRequestHeaders.Authorization;
        var name = "New City " + Ids.New().ToString("N")[^8..];

        using var wrong = await SendAsync(client, HttpMethod.Post, Path, Input(name, false, true, "invalid-password"));
        wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var created = await SendAsync(client, HttpMethod.Post, Path, Input(name, true, true));
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var config = await OrderingTestData.JsonAsync(created, Ct);
        var id = config.GetProperty("id").GetGuid();
        config.GetProperty("active").GetBoolean().ShouldBeFalse();
        config.GetProperty("radiusKm").GetDouble().ShouldBe(3);
        config.GetProperty("restaurantCount").GetInt32().ShouldBe(0);
        config.GetProperty("courierCount").GetInt32().ShouldBe(0);
        config.TryGetProperty("password", out _).ShouldBeFalse();

        using var duplicate = await SendAsync(client, HttpMethod.Post, Path, Input(name.ToUpperInvariant(), false, true));
        await OrderingTestData.ErrorAsync(duplicate, HttpStatusCode.Conflict, "CITY_EXISTS", Ct);
        using var incomplete = await SendAsync(client, HttpMethod.Put, $"{Path}/{id}", Input(name, true, false));
        incomplete.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var center = GeoPoint.Create(31.2, 51.8).Value;
        await using var requestScope = host.Services.CreateAsyncScope();
        var coverage = requestScope.ServiceProvider.GetRequiredService<IServiceAreaQuery>();
        (await coverage.CityAtAsync(center, Ct)).ShouldBeNull();

        using var updated = await SendAsync(client, HttpMethod.Put, $"{Path}/{id}", Input(name, true, true));
        updated.StatusCode.ShouldBe(HttpStatusCode.OK);
        var update = await OrderingTestData.JsonAsync(updated, Ct);
        update.GetProperty("active").GetBoolean().ShouldBeTrue();
        update.GetProperty("hours").GetProperty("days")[0].GetProperty("ranges")[0].GetProperty("from").GetString().ShouldBe("08:00");
        (await coverage.CityAtAsync(center, Ct)).ShouldBe(id);
        (await coverage.CityAtAsync(GeoPoint.Create(31.24, 51.8).Value, Ct)).ShouldBeNull();
        var phones = requestScope.ServiceProvider.GetRequiredService<ICitySupportPhoneReader>();
        (await phones.GetSupportPhoneAsync(id, Ct)).ShouldBe("03112345678");
        using var bypass = await SendAsync(client, HttpMethod.Put, $"/v1/admin/cities/{id}", new { name, enabled = false });
        await OrderingTestData.ErrorAsync(bypass, HttpStatusCode.Conflict, "CITY_SETTINGS_REQUIRED", Ct);

        var all = await client.GetFromJsonAsync<JsonElement>(Path, Ct);
        all.GetProperty("items").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == id)
            .GetProperty("supportPhone").GetString().ShouldBe("03112345678");
        await using var identity = IdentityDbContext.Create(fx.AppConnection);
        var entries = await identity.AuditEntries.Where(row => row.TargetId == id.ToString()).OrderBy(row => row.OccurredAt).ToArrayAsync(Ct);
        entries.Length.ShouldBe(2);
        var details = entries[1].Details.ShouldNotBeNull();
        var change = JsonSerializer.Deserialize<Dokoon.Modules.Identity.Contracts.AdminCitySettingsAudit>(details);
        change.ShouldNotBeNull().Before.ShouldNotBeNull().Active.ShouldBeFalse();
        change.After.Active.ShouldBeTrue();
        details.ShouldNotContain(ValidPassword);
    }

    [Fact]
    public async Task City_admin_cannot_list_or_create_city_settings()
    {
        var (signedIn, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, "zones.manage");
        using var admin = signedIn;
        using var host = fx.CreatePaymentApi(configureServices: services =>
        {
            services.AddSingleton<IAdminCityScope>(new AssignedCity(Ids.New()));
            services.AddSingleton<IAdminRiskConfirmation>(new Confirm());
        });
        using var client = host.Client();
        client.DefaultRequestHeaders.Authorization = admin.DefaultRequestHeaders.Authorization;
        using var read = await client.GetAsync(Path, Ct);
        read.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var create = await SendAsync(client, HttpMethod.Post, Path, Input("Another city", false, true));
        create.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static object Input(string name, bool active, bool hasHours, string password = ValidPassword) => new
    {
        name,
        active,
        center = new { lat = 31.2, lng = 51.8 },
        radiusKm = 3,
        hours = new { days = hasHours ? [new { day = 0, ranges = new[] { new { from = "08:00", to = "12:00" } } }] : Array.Empty<object>() },
        supportPhone = "03112345678",
        reason = "Update service coverage",
        password,
    };

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string uri, object value)
    {
        using var request = new HttpRequestMessage(method, uri) { Content = JsonContent.Create(value) };
        request.Headers.Add("Idempotency-Key", Ids.New().ToString());
        return await client.SendAsync(request, Ct);
    }

    private sealed class AssignedCity(Guid? id) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(id));
    }

    private sealed class Confirm : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
            => Task.FromResult(password == ValidPassword ? Result.Success() : Result.Failure(AdminActionErrors.InvalidPassword));
    }
}
