using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Ordering.Application.Admin;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class CityOrderPauseTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Route = "/v1/admin/settings/order-pauses";
    private const string PauseMessage = "Ordering will resume after inspection.";

    [Fact]
    public async Task Admin_pause_is_scoped_audited_and_blocks_only_new_checkout_in_the_city()
    {
        var ct = TestContext.Current.CancellationToken;
        var target = await new OrderingTestData(fx).CheckoutAsync(ct);
        var other = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var targetCustomer = target.Customer;
        using var targetManager = target.Manager;
        using var otherCustomer = other.Customer;
        using var otherManager = other.Manager;
        var targetDraft = target.Draft();
        var orderKey = Ids.New().ToString();
        using var before = await OrderingTestData.PlaceAsync(targetCustomer, targetDraft, ct, orderKey);
        before.StatusCode.ShouldBe(HttpStatusCode.Created);
        var existingId = (await OrderingTestData.JsonAsync(before, ct)).GetProperty("order").GetProperty("id").GetGuid();

        var password = Ids.New().ToString("N");
        var (authenticated, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct,
            AdminOrderPermissions.Read, AdminOrderPermissions.Manage);
        using var auth = authenticated;
        await using var globalApp = WithScope(null, password);
        await using var cityApp = WithScope(target.City.CityId, password);
        using var global = CopyAdmin(globalApp, auth);
        using var city = CopyAdmin(cityApp, auth);
        var cityRoute = $"{Route}/{target.City.CityId}";
        var initial = await city.GetFromJsonAsync<JsonElement>(Route, ct);
        initial.GetProperty("items").GetArrayLength().ShouldBe(1);
        initial.GetProperty("items")[0].GetProperty("paused").GetBoolean().ShouldBeFalse();
        using var denied = await PutAsync(city, cityRoute, Ids.New(), true, PauseMessage, password, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var missing = await PutAsync(global, $"{Route}/{Ids.New()}", Ids.New(), true, PauseMessage, password, ct);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var rejected = await PutAsync(global, cityRoute, Ids.New(), true, PauseMessage, "incorrect", ct);
        await OrderingTestData.ErrorAsync(rejected, HttpStatusCode.BadRequest, "CONFIRM_PASSWORD_INVALID", ct);
        using var invalid = await PutAsync(global, cityRoute, Ids.New(), true, "Bad", password, ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var key = Ids.New();
        using var paused = await PutAsync(global, cityRoute, key, true, PauseMessage, password, ct);
        paused.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var replay = await PutAsync(global, cityRoute, key, true, PauseMessage, password, ct);
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        var saved = await OrderingTestData.JsonAsync(paused, ct);
        (await OrderingTestData.JsonAsync(replay, ct)).GetRawText().ShouldBe(saved.GetRawText());
        using var forbiddenReplay = await PutAsync(city, cityRoute, key, true, PauseMessage, password, ct);
        forbiddenReplay.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var changedReplay = await PutAsync(global, cityRoute, key, false, string.Empty, password, ct);
        changedReplay.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        saved.GetProperty("cityId").GetGuid().ShouldBe(target.City.CityId);
        saved.GetProperty("paused").GetBoolean().ShouldBeTrue();
        saved.GetProperty("since").GetDateTimeOffset().ShouldBeGreaterThan(DateTimeOffset.UnixEpoch);

        using var quote = await targetCustomer.PostAsJsonAsync(OrderingTestData.QuotePath, targetDraft, ct);
        var problem = await OrderingTestData.ErrorAsync(quote, HttpStatusCode.Conflict, "ORDERING_PAUSED", ct);
        problem.GetProperty("message").GetString().ShouldBe(PauseMessage);
        using var blocked = await OrderingTestData.PlaceAsync(targetCustomer, targetDraft, ct);
        await OrderingTestData.ErrorAsync(blocked, HttpStatusCode.Conflict, "ORDERING_PAUSED", ct);
        using var existing = await targetCustomer.GetAsync($"/v1/orders/{existingId}", ct);
        existing.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var previousOrderRetry = await OrderingTestData.PlaceAsync(targetCustomer, targetDraft, ct, orderKey);
        previousOrderRetry.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var unaffected = await OrderingTestData.PlaceAsync(otherCustomer, other.Draft(), ct);
        unaffected.StatusCode.ShouldBe(HttpStatusCode.Created);

        await using var db = OrderingDbContext.Create(fx.AppConnection);
        var revisions = db.Database.SqlQuery<int>($"""
            SELECT COUNT(*)::integer AS "Value" FROM ordering.order_pause_revisions WHERE city_id = {target.City.CityId}
            """);
        (await revisions.SingleAsync(ct)).ShouldBe(1);
        using var resumed = await PutAsync(global, cityRoute, Ids.New(), false, string.Empty, password, ct);
        resumed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(resumed, ct)).GetProperty("since").ValueKind.ShouldBe(JsonValueKind.Null);
        using var newQuote = await targetCustomer.PostAsJsonAsync(OrderingTestData.QuotePath, targetDraft, ct);
        newQuote.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private WebApplicationFactory<Program> WithScope(Guid? cityId, string password)
        => fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAdminCityScope>(new AssignedScope(cityId));
            services.AddSingleton<IAdminRiskConfirmation>(new Confirmation(password));
        }));

    private static HttpClient CopyAdmin(WebApplicationFactory<Program> app, HttpClient source)
    {
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = source.DefaultRequestHeaders.Authorization;
        return client;
    }

    private static async Task<HttpResponseMessage> PutAsync(HttpClient client, string path, Guid key, bool paused, string message,
        string password, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path)
        {
            Content = JsonContent.Create(new { paused, message, reason = "  Verify city ordering pause  ", password }),
        };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request, ct);
    }

    private sealed class AssignedScope(Guid? cityId) : IAdminCityScope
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
