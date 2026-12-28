using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Finance.Infrastructure;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class FaultCostSettingsTests(ApiStackFixture fixture) : IClassFixture<ApiStackFixture>
{
    private const string Route = "/v1/admin/settings/fault-costs";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Fault_costs_require_a_finance_administrator()
    {
        var body = new { faultCancelFeePercent = 15, reason = "Verify fault cost access", password = Ids.New().ToString("N") };
        using var anonymous = fixture.Api.Client();
        using var guestRead = await anonymous.GetAsync(Route, Ct);
        guestRead.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var guestWrite = await SaveAsync(anonymous, Ids.New(), body);
        guestWrite.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var (client, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fixture, Ct, "orders.view");
        using var other = client;
        using var read = await other.GetAsync(Route, Ct);
        read.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var write = await SaveAsync(other, Ids.New(), body);
        write.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Fault_costs_are_confirmed_audited_and_published_to_the_reader()
    {
        var (client, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fixture, Ct, "payments.manage");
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

        var initial = await admin.GetFromJsonAsync<JsonElement>(Route, Ct);
        initial.GetProperty("faultCancelFeePercent").ValueKind.ShouldBe(JsonValueKind.Null);
        initial.GetProperty("defaultPercent").GetDecimal().ShouldBe(12);

        const string reason = "  Verify audited fault costs  ";
        using var keyless = await admin.PutAsJsonAsync(Route, new { faultCancelFeePercent = 15, reason, password }, Ct);
        keyless.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var omitted = await SaveAsync(admin, Ids.New(), new { reason, password });
        omitted.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var tooHigh = await SaveAsync(admin, Ids.New(), new { faultCancelFeePercent = 120, reason, password });
        await OrderingTestData.ErrorAsync(tooHigh, HttpStatusCode.BadRequest, "VALIDATION_FAILED", Ct);
        using var denied = await SaveAsync(admin, Ids.New(), new { faultCancelFeePercent = 15, reason, password = "wrong" });
        await OrderingTestData.ErrorAsync(denied, HttpStatusCode.BadRequest, "CONFIRM_PASSWORD_INVALID", Ct);

        var key = Ids.New();
        var change = new { faultCancelFeePercent = 15.5m, reason, password };
        using var saved = await SaveAsync(admin, key, change);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        using var replay = await SaveAsync(admin, key, change);
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.GetFromJsonAsync<JsonElement>(Route, Ct)).GetProperty("faultCancelFeePercent").GetDecimal().ShouldBe(15.5m);
        (await PercentForAsync(9)).ShouldBe(15.5m);

        using var cleared = await SaveAsync(admin, Ids.New(), new { faultCancelFeePercent = (decimal?)null, reason, password });
        cleared.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await PercentForAsync(9)).ShouldBe(9);

        await using (var services = fixture.Api.Services.CreateAsyncScope())
        {
            var rows = await services.ServiceProvider.GetRequiredService<FinanceDbContext>().Set<FinanceSettingsRevision>()
                .AsNoTracking().OrderBy(row => row.Id).ToArrayAsync(Ct);
            rows.Length.ShouldBe(2);
            rows.ShouldAllBe(row => row.Section == "fault-costs" && row.Reason == "Verify audited fault costs"
                && !row.ToString().Contains(password, StringComparison.Ordinal));
            rows[1].BeforeJson.ShouldContain("15.5");
            // The activity screen gets one row per saved change; the replay adds none.
            (await services.ServiceProvider.GetRequiredService<IdentityDbContext>().AuditEntries.AsNoTracking()
                .CountAsync(row => row.Action == "finance.fault-costs.updated" && row.TargetId == "global", Ct)).ShouldBe(2);
        }

        scope.CityId = Ids.New();
        using var cityRead = await admin.GetAsync(Route, Ct);
        await OrderingTestData.ErrorAsync(cityRead, HttpStatusCode.Forbidden, "FORBIDDEN_ROLE", Ct);
        using var cityReplay = await SaveAsync(admin, key, change);
        cityReplay.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private async Task<decimal> PercentForAsync(decimal commissionRate)
    {
        await using var scope = fixture.Api.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IFaultCostPolicy>().ReadAsync(Ct)).PercentFor(commissionRate);
    }

    private static async Task<HttpResponseMessage> SaveAsync(HttpClient client, Guid key, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, Route) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request, Ct);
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
