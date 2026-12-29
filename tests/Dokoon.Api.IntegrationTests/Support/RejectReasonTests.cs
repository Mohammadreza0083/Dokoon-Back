using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Support;

public sealed class RejectReasonTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Settings = "/v1/admin/support/settings";
    private const string Reasons = "/v1/r/reject-reasons";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_reason_saved_by_the_admin_is_the_one_restaurants_reject_with()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var order = await PersistedOrderTestData.SeedAsync(fx, checkout, OrderStatus.Placed, TimeProvider.System.GetUtcNow(), Ct);

        // A new database already has reasons, so a restaurant can always answer an order.
        var initial = await manager.GetFromJsonAsync<JsonElement>(Reasons, Ct);
        initial.GetArrayLength().ShouldBeGreaterThan(0);

        await SaveAsync(
            new { id = "busy", label = "Busy kitchen", fault = "RESTAURANT", appliesTo = new[] { "DELIVERY", "PICKUP" } },
            new { id = "no_pickup", label = "Counter closed", fault = "NONE", appliesTo = new[] { "PICKUP" } });

        var listed = await manager.GetFromJsonAsync<JsonElement>(Reasons, Ct);
        listed.EnumerateArray().Select(reason => reason.GetProperty("id").GetString()).ShouldBe(["busy", "no_pickup"]);
        listed[0].GetProperty("label").GetString().ShouldBe("Busy kitchen");
        listed[0].GetProperty("fault").GetString().ShouldBe("RESTAURANT");
        listed[0].GetProperty("appliesTo").EnumerateArray().Select(type => type.GetString()).ShouldBe(["DELIVERY", "PICKUP"]);

        // The seeded order is a delivery: a pickup-only reason does not apply to it.
        using var wrongType = await RejectAsync(manager, order.Id, "no_pickup");
        wrongType.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        using var rejected = await RejectAsync(manager, order.Id, "busy");
        rejected.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await rejected.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("rejectReason").GetString().ShouldBe("Busy kitchen");
    }

    private static Task<HttpResponseMessage> RejectAsync(HttpClient manager, Guid orderId, string reasonId)
        => manager.PostAsJsonAsync($"/v1/r/orders/{orderId}/reject", new { reasonId }, Ct);

    private async Task SaveAsync(params object[] rejectReasons)
    {
        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, "support.manage");
        using var original = admin;
        await using var app = fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAdminCityScope>(new GlobalScope());
            services.AddSingleton<IAdminRiskConfirmation>(new Confirmed());
        }));
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        client.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        var current = await client.GetFromJsonAsync<JsonElement>(Settings, Ct);

        using var saved = await client.PutAsJsonAsync(Settings, new
        {
            activeOrderGraceMinutes = 15,
            attachments = current.GetProperty("attachments"),
            reasons = current.GetProperty("reasons"),
            rejectReasons,
            reason = "Update the reject reasons",
            password = "fixture-confirmation",
        }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private sealed class GlobalScope : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(null));
    }

    private sealed class Confirmed : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
            => Task.FromResult(Result.Success());
    }
}
