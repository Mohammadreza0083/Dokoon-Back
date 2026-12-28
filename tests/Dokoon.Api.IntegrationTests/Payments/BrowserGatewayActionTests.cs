using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Dokoon.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class BrowserGatewayActionTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Route = "/v1/admin/gateways";
    private const string LegacyRoute = "/v1/admin/payments/gateways";
    private const string ZibalRequest = "/v1/request";
    private const string ZarinpalRequest = "/pg/v4/payment/request.json";
    private const string Reason = "Planned gateway change";
    private static readonly string Password = Ids.New().ToString("N");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_draft_is_tested_activated_and_made_default_before_the_old_default_is_archived()
    {
        var zibal = await SeedAsync("zibal", enabled: true);
        using var stub = new StubGatewayHandler();
        await using var api = Api(stub);
        using var client = await ClientAsync(api);
        var draft = await CreateAsync(client, "zarinpal");

        using var untested = await ActAsync(client, draft, "status", Status("ACTIVE"));
        await OrderingTestData.ErrorAsync(untested, HttpStatusCode.Conflict, "NOT_TESTED", Ct);
        using var inactive = await ActAsync(client, draft, "default", Confirm());
        await OrderingTestData.ErrorAsync(inactive, HttpStatusCode.Conflict, "NOT_ACTIVE", Ct);

        stub.Script(ZarinpalRequest, """{"data":[],"errors":{"code":-11}}""");
        var failed = await TestAsync(client, draft);
        failed.GetProperty("ok").GetBoolean().ShouldBeFalse();
        failed.GetProperty("message").GetString().ShouldNotBeNullOrWhiteSpace();
        (await ItemAsync(client, draft)).GetProperty("tested").GetBoolean().ShouldBeFalse();

        stub.Script(ZarinpalRequest, """{"data":{"code":100,"authority":"A0001"},"errors":[]}""");
        var passed = await TestAsync(client, draft);
        passed.GetProperty("ok").GetBoolean().ShouldBeTrue();
        passed.GetProperty("latencyMs").GetInt32().ShouldBeGreaterThanOrEqualTo(0);
        passed.GetRawText().ShouldNotContain("A0001");
        var tested = await ItemAsync(client, draft);
        tested.GetProperty("tested").GetBoolean().ShouldBeTrue();
        tested.GetProperty("status").GetString().ShouldBe("TEST");

        var key = Ids.New();
        var active = await OkAsync(await ActAsync(client, draft, "status", Status("ACTIVE"), key));
        active.GetProperty("status").GetString().ShouldBe("ACTIVE");
        active.GetProperty("isDefault").GetBoolean().ShouldBeFalse();
        (await OkAsync(await ActAsync(client, draft, "status", Status("ACTIVE"), key))).GetRawText().ShouldBe(active.GetRawText());
        using var reused = await ActAsync(client, draft, "status", Status("OFF"), key);
        await OrderingTestData.ErrorAsync(reused, HttpStatusCode.Conflict, "CONFLICT", Ct);
        (await DefaultsAsync(client)).ShouldBe([zibal]);

        (await OkAsync(await ActAsync(client, draft, "default", Confirm()))).GetProperty("isDefault").GetBoolean().ShouldBeTrue();
        (await DefaultsAsync(client)).ShouldBe([draft]);
        foreach (var (action, body) in new[] { ("status", Status("OFF")), ("archive", Confirm()) })
        {
            using var last = await ActAsync(client, draft, action, body);
            await OrderingTestData.ErrorAsync(last, HttpStatusCode.Conflict, "LAST_DEFAULT", Ct);
        }

        using var legacyDisable = await client.PatchAsJsonAsync($"{LegacyRoute}/{draft}", new { enabled = false }, Ct);
        await OrderingTestData.ErrorAsync(legacyDisable, HttpStatusCode.Conflict, "LAST_DEFAULT", Ct);

        var payment = await SeedPaymentAsync("zibal");
        using var inFlight = await ActAsync(client, zibal, "archive", Confirm());
        inFlight.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await OrderingTestData.JsonAsync(inFlight, Ct);
        problem.GetProperty("code").GetString().ShouldBe("IN_FLIGHT");
        problem.GetProperty("message").GetString()!.ShouldContain("1");
        await using (var db = PaymentsDbContext.Create(fx.AppConnection))
        {
            var row = await db.Payments.SingleAsync(value => value.Id == payment, Ct);
            row.Fail("not_paid", TimeProvider.System.GetUtcNow());
            row.ClearDomainEvents();
            await db.SaveChangesAsync(Ct);
        }

        var archiveKey = Ids.New();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var archived = await ActAsync(client, zibal, "archive", Confirm(), archiveKey);
            archived.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await ItemsAsync(client)).Select(item => item.GetProperty("id").GetGuid()).ShouldBe([draft]);
        await using (var db = PaymentsDbContext.Create(fx.AppConnection))
        {
            (await db.Payments.AnyAsync(value => value.Id == payment, Ct)).ShouldBeTrue();
            var audit = await db.Set<BrowserGatewayActionRevision>().AsNoTracking().Where(row => row.GatewayId == zibal).ToListAsync(Ct);
            audit.Count.ShouldBe(1);
            audit[0].Reason.ShouldBe(Reason);
        }

        (await ActivityLogAsync(zibal, 1)).ShouldBe(["payments.gateway.archived"]);
        (await ActivityLogAsync(draft, 4)).ShouldBe(["payments.gateway.activated", "payments.gateway.made-default",
            "payments.gateway.test-failed", "payments.gateway.test-passed"], ignoreOrder: true);

        using var gone = await client.PostAsync($"{Route}/{zibal}/test", null, Ct);
        gone.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var legacyReturn = await client.PostAsJsonAsync(LegacyRoute, new { kind = "zibal", priority = 1 }, Ct);
        await OrderingTestData.ErrorAsync(legacyReturn, HttpStatusCode.Conflict, "GATEWAY_EXISTS", Ct);
        var restored = await CreateAsync(client, "zibal");
        (await ItemAsync(client, restored)).GetProperty("status").GetString().ShouldBe("TEST");
        using var legacyDelete = await client.DeleteAsync($"{LegacyRoute}/{restored}", Ct);
        await OrderingTestData.ErrorAsync(legacyDelete, HttpStatusCode.Conflict, "GATEWAY_ARCHIVE_REQUIRED", Ct);
    }

    [Fact]
    public async Task A_changed_credential_invalidates_the_earlier_test()
    {
        await SeedAsync("zarinpal", enabled: true);
        var zibal = await SeedAsync("zibal", enabled: false, clear: false);
        using var stub = new StubGatewayHandler();
        stub.Script(ZibalRequest, """{"result":100,"trackId":3001}""");
        await using (var api = Api(stub))
        {
            using var client = await ClientAsync(api);
            (await TestAsync(client, zibal)).GetProperty("ok").GetBoolean().ShouldBeTrue();
            (await ItemAsync(client, zibal)).GetProperty("tested").GetBoolean().ShouldBeTrue();
        }

        await using var rotated = Api(stub, new() { ["Payments:Gateways:Zibal:Merchant"] = $"fixture-{Ids.New():N}" });
        using var after = await ClientAsync(rotated);
        (await ItemAsync(after, zibal)).GetProperty("tested").GetBoolean().ShouldBeFalse();
        using var activate = await ActAsync(after, zibal, "status", Status("ACTIVE"));
        await OrderingTestData.ErrorAsync(activate, HttpStatusCode.Conflict, "NOT_TESTED", Ct);
    }

    [Fact]
    public async Task A_gateway_that_cannot_be_tested_answers_the_failure_shape_without_calling_a_provider()
    {
        var zibal = await SeedAsync("zibal", enabled: true);
        using var stub = new StubGatewayHandler();
        await using var api = Api(stub, new() { ["Payments:Gateways:Zibal:Merchant"] = string.Empty });
        using var client = await ClientAsync(api);

        (await TestAsync(client, zibal)).GetProperty("ok").GetBoolean().ShouldBeFalse();

        stub.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task New_payments_start_with_the_default_whatever_the_priority()
    {
        await SeedAsync("zibal", enabled: true, priority: 1);
        var zarinpal = await SeedAsync("zarinpal", enabled: true, priority: 90, clear: false);
        using var stub = new StubGatewayHandler();
        stub.Script(ZarinpalRequest, """{"data":{"code":100,"authority":"A0002"},"errors":[]}""");
        await using var api = Api(stub);
        using var client = await ClientAsync(api);
        await OkAsync(await ActAsync(client, zarinpal, "default", Confirm()));

        await using var scope = api.Services.CreateAsyncScope();
        var started = await scope.ServiceProvider.GetRequiredService<IPaymentInitiator>().StartAsync(
            new PaymentStartRequest(Ids.New(), Ids.New(), 100_000, TimeProvider.System.GetUtcNow().AddMinutes(10), null), Ct);

        started.Value.Provider.ShouldBe("zarinpal");
    }

    [Fact]
    public async Task Concurrent_changes_always_leave_exactly_one_active_default()
    {
        var zibal = await SeedAsync("zibal", enabled: true);
        var zarinpal = await SeedAsync("zarinpal", enabled: true, clear: false);
        using var stub = new StubGatewayHandler();
        await using var api = Api(stub);
        using var client = await ClientAsync(api);
        await OkAsync(await ActAsync(client, zibal, "default", Confirm()));

        for (var round = 0; round < 5; round++)
        {
            var responses = await Task.WhenAll(
                ActAsync(client, zibal, "default", Confirm()), ActAsync(client, zarinpal, "default", Confirm()),
                ActAsync(client, zibal, "default", Confirm()), ActAsync(client, zarinpal, "default", Confirm()));
            foreach (var response in responses) await OkAsync(response);
            (await StoredDefaultsAsync()).Count.ShouldBe(1);
        }

        var key = Ids.New();
        var same = await Task.WhenAll(ActAsync(client, zibal, "default", Confirm(), key), ActAsync(client, zibal, "default", Confirm(), key));
        foreach (var response in same) await OkAsync(response);

        var off = await Task.WhenAll(ActAsync(client, zibal, "status", Status("OFF")), ActAsync(client, zarinpal, "status", Status("OFF")),
            ActAsync(client, zarinpal, "default", Confirm()));
        off.ShouldAllBe(response => response.StatusCode == HttpStatusCode.OK || response.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in off) response.Dispose();
        var stored = (await StoredDefaultsAsync()).ShouldHaveSingleItem();
        stored.Enabled.ShouldBeTrue();
        (await DefaultsAsync(client)).ShouldBe([stored.Id]);
    }

    [Fact]
    public async Task The_database_refuses_a_second_default_and_a_disabled_default()
    {
        var zibal = await SeedAsync("zibal", enabled: true);
        await SeedAsync("zarinpal", enabled: true, clear: false);
        await using var db = PaymentsDbContext.Create(fx.AppConnection);

        (await Should.ThrowAsync<PostgresException>(() => db.GatewaySettings.ExecuteUpdateAsync(
            set => set.SetProperty(row => row.IsDefault, true), Ct))).SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
        (await Should.ThrowAsync<PostgresException>(() => db.GatewaySettings.Where(row => row.Id == zibal).ExecuteUpdateAsync(
            set => set.SetProperty(row => row.IsDefault, true).SetProperty(row => row.Enabled, false), Ct)))
            .SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    }

    [Theory]
    [InlineData("test")]
    [InlineData("status")]
    [InlineData("default")]
    [InlineData("archive")]
    public async Task Only_a_super_admin_with_the_permission_may_act(string action)
    {
        var zibal = await SeedAsync("zibal", enabled: true);
        using var stub = new StubGatewayHandler();
        await using var api = Api(stub);
        using var anonymous = api.Client();
        (await StatusOfAsync(anonymous, zibal, action)).ShouldBe(HttpStatusCode.Unauthorized);
        using var viewer = await ClientAsync(api, "users.view");
        (await StatusOfAsync(viewer, zibal, action)).ShouldBe(HttpStatusCode.Forbidden);
        await using var cityApi = Api(stub, cityId: Ids.New());
        using var city = await ClientAsync(cityApi);
        (await StatusOfAsync(city, zibal, action)).ShouldBe(HttpStatusCode.Forbidden);

        using var super = await ClientAsync(api);
        (await StatusOfAsync(super, Ids.New(), action)).ShouldBe(HttpStatusCode.NotFound);
        stub.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Risky_actions_need_a_valid_confirmation()
    {
        var zibal = await SeedAsync("zibal", enabled: true);
        using var stub = new StubGatewayHandler();
        await using var api = Api(stub);
        using var client = await ClientAsync(api);

        using var wrong = await ActAsync(client, zibal, "default", new { reason = Reason, password = "wrong" });
        await OrderingTestData.ErrorAsync(wrong, HttpStatusCode.BadRequest, "CONFIRM_PASSWORD_INVALID", Ct);
        using var locked = await ActAsync(client, zibal, "archive", new { reason = Reason, password = "locked" });
        await OrderingTestData.ErrorAsync(locked, HttpStatusCode.Locked, "LOCKED", Ct);
        using var shortReason = await ActAsync(client, zibal, "archive", new { reason = "  short    ", password = Password });
        await OrderingTestData.ErrorAsync(shortReason, HttpStatusCode.BadRequest, "VALIDATION_FAILED", Ct);
        using var unknown = await ActAsync(client, zibal, "status", Status("TEST"));
        await OrderingTestData.ErrorAsync(unknown, HttpStatusCode.BadRequest, "VALIDATION_FAILED", Ct);
        using var noKey = await client.PostAsJsonAsync($"{Route}/{zibal}/default", Confirm(), Ct);
        noKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await StoredDefaultsAsync()).ShouldBeEmpty();
    }

    private StackApiFactory Api(StubGatewayHandler stub, Dictionary<string, string?>? overrides = null, Guid? cityId = null)
        => fx.CreatePaymentApi(overrides, services =>
        {
            services.AddSingleton<IAdminCityScope>(new Assignment(cityId));
            services.AddSingleton<IAdminRiskConfirmation>(new Confirmation());
        }, _ => new Transport(stub));

    private async Task<HttpClient> ClientAsync(StackApiFactory api, string permission = "payments.manage")
    {
        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, permission);
        using var original = admin;
        var client = api.Client();
        client.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        return client;
    }

    private async Task<Guid> SeedAsync(string kind, bool enabled, int priority = 20, bool clear = true)
    {
        var now = TimeProvider.System.GetUtcNow();
        var setting = PaymentGatewaySetting.Add(kind, priority, now).Value;
        if (enabled) setting.Enable(true, now).IsSuccess.ShouldBeTrue();
        await using var db = PaymentsDbContext.Create(fx.AppConnection);
        if (clear)
        {
            await db.GatewaySettings.ExecuteDeleteAsync(Ct);
            await db.Payments.ExecuteDeleteAsync(Ct);
        }

        db.GatewaySettings.Add(setting);
        await db.SaveChangesAsync(Ct);
        return setting.Id;
    }

    private async Task<Guid> SeedPaymentAsync(string kind)
    {
        var now = TimeProvider.System.GetUtcNow();
        var payment = Payment.Initiate(Ids.New(), Ids.New(), 100_000, kind, now.AddMinutes(30), now);
        await using var db = PaymentsDbContext.Create(fx.AppConnection);
        db.Payments.Add(payment);
        await db.SaveChangesAsync(Ct);
        return payment.Id;
    }

    private async Task<List<PaymentGatewaySetting>> StoredDefaultsAsync()
    {
        await using var db = PaymentsDbContext.Create(fx.AppConnection);
        return await db.GatewaySettings.AsNoTracking().Where(row => row.IsDefault).ToListAsync(Ct);
    }

    private async Task<string[]> ActivityLogAsync(Guid gateway, int expected)
    {
        await using var identity = IdentityDbContext.Create(fx.AppConnection);
        var target = gateway.ToString();
        string[] actions = [];
        for (var attempt = 0; attempt < 100 && actions.Length < expected; attempt++)
        {
            if (attempt > 0) await Task.Delay(200, Ct);
            actions = await identity.AuditEntries.AsNoTracking().Where(row => row.TargetId == target).Select(row => row.Action).ToArrayAsync(Ct);
        }

        return actions;
    }

    private static object Confirm() => new { reason = Reason, password = Password };
    private static object Status(string status) => new { status, reason = Reason, password = Password };

    private static async Task<Guid> CreateAsync(HttpClient client, string provider)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route)
        {
            Content = JsonContent.Create(new { name = "Panel gateway", provider, feePercent = 1m, reason = Reason, password = Password }),
        };
        request.Headers.Add("Idempotency-Key", Ids.New().ToString());
        using var response = await client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("id").GetGuid();
    }

    private static async Task<HttpResponseMessage> ActAsync(HttpClient client, Guid id, string action, object body, Guid? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Route}/{id}/{action}") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", (key ?? Ids.New()).ToString());
        return await client.SendAsync(request, Ct);
    }

    private static async Task<HttpStatusCode> StatusOfAsync(HttpClient client, Guid id, string action)
    {
        using var response = await ActAsync(client, id, action, Status("ACTIVE"));
        return response.StatusCode;
    }

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            return await OrderingTestData.JsonAsync(response, Ct);
        }
    }

    private static async Task<JsonElement> TestAsync(HttpClient client, Guid id)
        => await OkAsync(await client.PostAsync($"{Route}/{id}/test", null, Ct));

    private static async Task<JsonElement[]> ItemsAsync(HttpClient client)
        => [.. (await client.GetFromJsonAsync<JsonElement>(Route, Ct)).GetProperty("items").EnumerateArray()];

    private static async Task<JsonElement> ItemAsync(HttpClient client, Guid id)
        => (await ItemsAsync(client)).Single(item => item.GetProperty("id").GetGuid() == id);

    private static async Task<Guid[]> DefaultsAsync(HttpClient client)
        => [.. (await ItemsAsync(client)).Where(item => item.GetProperty("isDefault").GetBoolean())
            .Select(item => item.GetProperty("id").GetGuid())];

    private sealed class Transport(StubGatewayHandler stub) : HttpMessageHandler
    {
        private readonly HttpMessageInvoker _invoker = new(stub, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _invoker.SendAsync(request, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing) _invoker.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class Assignment(Guid? cityId) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(cityId));
    }

    private sealed class Confirmation : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
        {
            var now = TimeProvider.System.GetUtcNow();
            return Task.FromResult(password == Password ? Result.Success()
                : Result.Failure(password == "locked" ? AdminActionErrors.Locked(now.AddMinutes(1), now) : AdminActionErrors.InvalidPassword));
        }
    }
}
