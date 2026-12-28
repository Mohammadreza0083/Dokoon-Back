using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.Modules.Customers.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Customers;

public sealed class AdminCustomerEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task City_scope_is_enforced_and_customer_search_masks_full_mobile()
    {
        var ct = TestContext.Current.CancellationToken;
        var city = Ids.New();
        var otherCity = Ids.New();
        var allowed = await CreateCustomerAsync(city, ct);
        var outside = await CreateCustomerAsync(otherCity, ct);
        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "users.view");
        using var original = admin;
        await using var app = fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IAdminCityScope>(new AssignedCity(city))));
        using var scoped = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        scoped.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;

        using var defaultScope = await original.GetAsync("/v1/admin/customers", ct);
        defaultScope.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        foreach (var zero in new[] { '0', '\u06F0', '\u0660' })
        {
            var query = Uri.EscapeDataString(new string(allowed.Phone.Select(c => (char)(zero + c - '0')).ToArray()));
            using var masked = await scoped.GetAsync($"/v1/admin/customers?cityId={otherCity}&q={query}", ct);
            masked.StatusCode.ShouldBe(HttpStatusCode.OK);
            var body = await masked.Content.ReadAsStringAsync(ct);
            body.ShouldContain(allowed.Id.ToString());
            body.ShouldContain("***");
            body.ShouldNotContain(allowed.Phone);
        }

        using var orderHistory = await scoped.GetAsync($"/v1/admin/customers/{allowed.Id}/orders", ct);
        orderHistory.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var inaccessible = await scoped.GetAsync($"/v1/admin/customers/{outside.Id}", ct);
        inaccessible.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Block_requires_confirmation_and_persists_a_single_action_for_replayed_requests()
    {
        var ct = TestContext.Current.CancellationToken;
        var city = Ids.New();
        var target = await CreateCustomerAsync(city, ct);
        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "users.ban");
        using var original = admin;
        var password = Ids.New().ToString("N");
        var assignment = new AssignedCity(city);
        await using var app = fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAdminCityScope>(assignment);
            services.AddSingleton<IAdminRiskConfirmation>(new TestConfirmation(password));
        }));
        using var scoped = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        scoped.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;

        using var denied = await SendBlockAsync(scoped, target.Id, Ids.New(), string.Empty, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var failedConfirmation = await SendBlockAsync(scoped, target.Id, Ids.New(), Ids.New().ToString("N"), ct);
        failedConfirmation.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var key = Ids.New();
        using var blocked = await SendBlockAsync(scoped, target.Id, key, password, ct);
        blocked.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var replay = await SendBlockAsync(scoped, target.Id, key, password, ct);
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        assignment.CityId = Ids.New();
        using var afterReassignment = await SendBlockAsync(scoped, target.Id, key, password, ct);
        afterReassignment.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CustomersDbContext>();
        (await db.Profiles.SingleAsync(profile => profile.Id == target.Id, ct)).OrderBlocked.ShouldBeTrue();
        (await db.AdminActions.CountAsync(action => action.CustomerId == target.Id && action.Action == CustomerAdminAction.Block, ct))
            .ShouldBe(1);
    }

    [Fact]
    public async Task Deletion_request_records_one_action_without_deleting_the_customer()
    {
        var ct = TestContext.Current.CancellationToken;
        var city = Ids.New();
        var target = await CreateCustomerAsync(city, ct);
        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "users.ban");
        using var original = admin;
        var password = Ids.New().ToString("N");
        await using var app = fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAdminCityScope>(new AssignedCity(city));
            services.AddSingleton<IAdminRiskConfirmation>(new TestConfirmation(password));
        }));
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;

        var firstKey = Ids.New();
        using var first = await SendDeletionRequestAsync(client, target.Id, firstKey, password, ct);
        first.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        using var replay = await SendDeletionRequestAsync(client, target.Id, firstKey, password, ct);
        replay.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        using var duplicate = await SendDeletionRequestAsync(client, target.Id, Ids.New(), password, ct);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var firstBody = await first.Content.ReadAsStringAsync(ct);
        (await replay.Content.ReadAsStringAsync(ct)).ShouldBe(firstBody);
        using var firstRequest = JsonDocument.Parse(firstBody);
        using var duplicateRequest = JsonDocument.Parse(await duplicate.Content.ReadAsStringAsync(ct));
        duplicateRequest.RootElement.GetProperty("id").GetGuid().ShouldBe(firstRequest.RootElement.GetProperty("id").GetGuid());

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CustomersDbContext>();
        (await db.Profiles.SingleAsync(profile => profile.Id == target.Id, ct)).IsDeleted.ShouldBeFalse();
        (await db.AdminActions.CountAsync(action => action.CustomerId == target.Id && action.Action == CustomerAdminAction.RequestDeletion, ct))
            .ShouldBe(1);
    }

    private static async Task<HttpResponseMessage> SendDeletionRequestAsync(HttpClient client, Guid targetId, Guid key,
        string password, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/admin/customers/{targetId}/deletion-requests")
        {
            Content = JsonContent.Create(new { reason = "Customer requested account deletion", password }),
        };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request, ct);
    }

    private static async Task<HttpResponseMessage> SendBlockAsync(HttpClient client, Guid targetId, Guid key,
        string password, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/v1/admin/customers/{targetId}/block")
        {
            Content = JsonContent.Create(new { blocked = true, reason = "Order restriction under review", password }),
        };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request, ct);
    }

    private async Task<(Guid Id, string Phone)> CreateCustomerAsync(Guid cityId, CancellationToken ct)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var identity = services.GetRequiredService<IdentityDbContext>();
        var account = User.Register(PhoneNumber.Create(ApiStackFixture.NewPhone()).Value, now);
        identity.Users.Add(account);
        await identity.SaveChangesAsync(ct);
        var customers = services.GetRequiredService<CustomersDbContext>();
        var profile = CustomerProfile.Create(account.Id, Ids.New().ToString("N")[..12], now);
        profile.MoveTo(cityId);
        customers.Profiles.Add(profile);
        await customers.SaveChangesAsync(ct);
        return (account.Id, account.Phone);
    }

    private sealed class AssignedCity(Guid cityId) : IAdminCityScope
    {
        public Guid CityId { get; set; } = cityId;

        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(CityId));
    }

    private sealed class TestConfirmation(string expected) : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
            => Task.FromResult(password == expected ? Result.Success() : Result.Failure(CommonErrors.Forbidden));
    }
}
