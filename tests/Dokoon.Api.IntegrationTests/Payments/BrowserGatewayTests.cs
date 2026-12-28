using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class BrowserGatewayTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Route = "/v1/admin/gateways";
    private const string CredentialFixture = "fixture-private-credential";

    [Fact]
    public async Task Browser_list_uses_actual_routing_and_env_backed_drafts_cannot_alter_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = TimeProvider.System.GetUtcNow();
        var current = PaymentGatewaySetting.Add("zibal", 20, now).Value;
        current.Enable(true, now).IsSuccess.ShouldBeTrue();
        await using (var db = PaymentsDbContext.Create(fx.AppConnection))
        {
            await db.GatewaySettings.ExecuteDeleteAsync(ct);
            db.GatewaySettings.Add(current);
            db.Payments.Add(Payment.Initiate(Ids.New(), Ids.New(), 100_000, "zibal", now.AddMinutes(30), now));
            await db.SaveChangesAsync(ct);
        }

        var password = Ids.New().ToString("N");
        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "payments.manage");
        using var original = admin;
        await using var app = fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAdminCityScope>(new Assignment(null));
            services.AddSingleton<IAdminRiskConfirmation>(new Confirmation(password));
        }));
        using var client = AdminClient(app, original);
        var listing = await client.GetFromJsonAsync<JsonElement>(Route, ct);
        listing.GetProperty("providers").GetArrayLength().ShouldBe(2);
        var active = listing.GetProperty("items")[0];
        active.GetProperty("isDefault").GetBoolean().ShouldBeTrue();
        active.GetProperty("tested").GetBoolean().ShouldBeFalse();
        active.GetProperty("inFlight").GetInt32().ShouldBe(1);
        active.TryGetProperty("secret", out _).ShouldBeFalse();

        var baseInput = new { name = "Browser gateway", provider = "zarinpal", feePercent = 1.75m, reason = "Register provider draft", password };
        using var credentials = await WriteAsync(client, HttpMethod.Post, Route, Ids.New(),
            new { baseInput.name, baseInput.provider, baseInput.feePercent, baseInput.reason, baseInput.password, secret = CredentialFixture }, ct);
        await OrderingTestData.ErrorAsync(credentials, HttpStatusCode.BadRequest, "GATEWAY_CREDENTIALS_ENV_MANAGED", ct);
        (await credentials.Content.ReadAsStringAsync(ct)).ShouldNotContain(CredentialFixture);
        using var wrong = await WriteAsync(client, HttpMethod.Post, Route, Ids.New(),
            new { baseInput.name, baseInput.provider, baseInput.feePercent, baseInput.reason, password = "wrong" }, ct);
        await OrderingTestData.ErrorAsync(wrong, HttpStatusCode.BadRequest, "CONFIRM_PASSWORD_INVALID", ct);

        var key = Ids.New();
        using var created = await WriteAsync(client, HttpMethod.Post, Route, key, baseInput, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var draft = await OrderingTestData.JsonAsync(created, ct);
        draft.GetProperty("status").GetString().ShouldBe("TEST");
        draft.GetProperty("isDefault").GetBoolean().ShouldBeFalse();
        draft.GetProperty("tested").GetBoolean().ShouldBeFalse();
        var draftId = draft.GetProperty("id").GetGuid();
        using var replay = await WriteAsync(client, HttpMethod.Post, Route, key, baseInput, ct);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await OrderingTestData.JsonAsync(replay, ct)).GetRawText().ShouldBe(draft.GetRawText());
        using var attemptedEnable = await client.PatchAsJsonAsync($"/v1/admin/payments/gateways/{draftId}", new { enabled = true }, ct);
        await OrderingTestData.ErrorAsync(attemptedEnable, HttpStatusCode.Conflict, "NOT_TESTED", ct);

        var edit = new { name = "Renamed gateway", feePercent = 2m, reason = "Rename configured provider", password };
        using var saved = await WriteAsync(client, HttpMethod.Put, $"{Route}/{current.Id}", Ids.New(), edit, ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var renamed = await OrderingTestData.JsonAsync(saved, ct);
        renamed.GetProperty("name").GetString().ShouldBe(edit.name);
        renamed.GetProperty("isDefault").GetBoolean().ShouldBeTrue();
        renamed.GetProperty("feePercent").GetDecimal().ShouldBe(2m);

        await using var cityApp = fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IAdminCityScope>(new Assignment(Ids.New()))));
        using var city = AdminClient(cityApp, original);
        using var denied = await city.GetAsync(Route, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static HttpClient AdminClient(WebApplicationFactory<Program> app, HttpClient original)
    {
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        return client;
    }

    private static async Task<HttpResponseMessage> WriteAsync(HttpClient client, HttpMethod method, string route, Guid key,
        object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, route) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request, ct);
    }

    private sealed class Assignment(Guid? cityId) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(cityId));
    }

    private sealed class Confirmation(string expected) : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
            => Task.FromResult(password == expected ? Result.Success() : Result.Failure(AdminActionErrors.InvalidPassword));
    }
}
