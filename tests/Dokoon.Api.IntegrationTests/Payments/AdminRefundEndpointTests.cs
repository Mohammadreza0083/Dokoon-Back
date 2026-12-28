using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class AdminRefundEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Path = "/v1/admin/payments/refunds";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Admin_without_payments_manage_cannot_list_or_complete_refunds()
    {
        var refund = await SeedRefundAsync(completed: false);
        var (client, _) = await SignedInAdminAsync(fx, Ct, AdminPermissions.UsersView);
        using var original = client;
        await using var app = WithScope(null);
        using var admin = AdminClient(app, original);

        using var list = await admin.GetAsync(Path + "?status=manual_required", Ct);
        using var complete = await admin.PostAsJsonAsync($"{Path}/{refund.Id}/complete", new { bankReference = "BANK1234" }, Ct);

        list.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        complete.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_filters_by_manual_required_and_returns_the_refund_fields()
    {
        var manual = await SeedRefundAsync(completed: false);
        var completed = await SeedRefundAsync(completed: true);
        var (client, _) = await SignedInAdminAsync(fx, Ct, "payments.manage");
        using var original = client;
        await using var app = WithScope(null);
        using var admin = AdminClient(app, original);

        using var response = await admin.GetAsync(Path + "?status=manual_required", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await OrderingTestData.JsonAsync(response, Ct);
        var items = body.GetProperty("items").EnumerateArray().ToArray();
        items.ShouldAllBe(item => item.GetProperty("status").GetString() == "manual_required");
        items.ShouldNotContain(item => item.GetProperty("id").GetGuid() == completed.Id);
        var row = items.Single(item => item.GetProperty("id").GetGuid() == manual.Id);
        row.GetProperty("orderId").GetGuid().ShouldBe(manual.OrderId);
        row.GetProperty("amount").GetInt64().ShouldBe(125_000L);
        row.GetProperty("reason").GetString().ShouldBe("rejected");
        row.GetProperty("createdAt").GetDateTimeOffset().ShouldBe(manual.CreatedAt, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Completing_a_manual_refund_returns_ok_and_appends_an_audit_row()
    {
        var refund = await SeedRefundAsync(completed: false);
        var (client, adminId) = await SignedInAdminAsync(fx, Ct, "payments.manage");
        using var original = client;
        await using var app = WithScope(null);
        using var admin = AdminClient(app, original);

        using var response = await admin.PostAsJsonAsync($"{Path}/{refund.Id}/complete", new { bankReference = "BANK1234" }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await using var db = IdentityDbContext.Create(fx.AppConnection);
        var entry = await db.AuditEntries.AsNoTracking().SingleAsync(value => value.TargetId == refund.Id.ToString(), Ct);
        var adminPhone = await db.AdminUsers.Where(value => value.Id == adminId).Select(value => value.Phone).SingleAsync(Ct);
        var userId = await db.Users.Where(value => value.Phone == adminPhone).Select(value => value.Id).SingleAsync(Ct);
        entry.ActorId.ShouldBeOneOf(adminId, userId);
        entry.Action.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Completing_an_already_completed_refund_returns_refund_state_conflict()
    {
        var refund = await SeedRefundAsync(completed: false);
        var (client, _) = await SignedInAdminAsync(fx, Ct, "payments.manage");
        using var original = client;
        await using var app = WithScope(null);
        using var admin = AdminClient(app, original);
        var path = $"{Path}/{refund.Id}/complete";
        using var first = await admin.PostAsJsonAsync(path, new { bankReference = "BANK1234" }, Ct);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var second = await admin.PostAsJsonAsync(path, new { bankReference = "BANK5678" }, Ct);

        await OrderingTestData.ErrorAsync(second, HttpStatusCode.Conflict, "REFUND_STATE_CONFLICT", Ct);
        await using var db = IdentityDbContext.Create(fx.AppConnection);
        (await db.AuditEntries.CountAsync(value => value.TargetId == refund.Id.ToString(), Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task City_admin_can_only_list_and_complete_own_city_refunds()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var order = await PersistedOrderTestData.SeedAsync(fx, checkout, OrderStatus.Rejected, TimeProvider.System.GetUtcNow(), Ct,
            publishEvents: false);
        var refund = await SeedRefundAsync(completed: false, order.Id);
        var orphan = await SeedRefundAsync(completed: false);
        var (client, _) = await SignedInAdminAsync(fx, Ct, "payments.manage");
        using var original = client;
        await using var otherApp = WithScope(Ids.New());
        using var other = AdminClient(otherApp, original);
        using var deniedList = await other.GetAsync(Path + "?status=manual_required", Ct);
        deniedList.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(deniedList, Ct)).GetProperty("items").GetArrayLength().ShouldBe(0);
        using var denied = await other.PostAsJsonAsync($"{Path}/{refund.Id}/complete", new { bankReference = "BANK1234" }, Ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await using var ownApp = WithScope(checkout.City.CityId);
        using var own = AdminClient(ownApp, original);
        using var list = await own.GetAsync(Path + "?status=manual_required", Ct);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rows = (await OrderingTestData.JsonAsync(list, Ct)).GetProperty("items").EnumerateArray().ToArray();
        rows.ShouldHaveSingleItem().GetProperty("id").GetGuid().ShouldBe(refund.Id);
        using var orphanDenied = await own.PostAsJsonAsync($"{Path}/{orphan.Id}/complete", new { bankReference = "BANK1234" }, Ct);
        orphanDenied.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var completed = await own.PostAsJsonAsync($"{Path}/{refund.Id}/complete", new { bankReference = "BANK1234" }, Ct);
        completed.StatusCode.ShouldBe(HttpStatusCode.OK);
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

    private async Task<Refund> SeedRefundAsync(bool completed, Guid? existingOrderId = null)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var orderId = existingOrderId ?? Ids.New();
        var payment = Payment.Initiate(orderId, Ids.New(), 125_000L, "zibal", now.AddMinutes(15), now);
        payment.Attach(Ids.New().ToString("N"));
        payment.Succeed(new GatewayVerification(true, 1_250_000L, "BANK0001", null), now).IsSuccess.ShouldBeTrue();
        payment.ClearDomainEvents();
        var refund = Refund.Request(payment.Id, orderId, 125_000L, "rejected", now);
        refund.RequireManual(now);
        if (completed)
            refund.Complete("BANK0002", null, now).IsSuccess.ShouldBeTrue();
        refund.ClearDomainEvents();

        db.Set<Payment>().Add(payment);
        db.Set<Refund>().Add(refund);
        await db.SaveChangesAsync(Ct);
        return refund;
    }

    internal static async Task<(HttpClient Client, Guid AdminId)> SignedInAdminAsync(ApiStackFixture fx, CancellationToken ct,
        params string[] permissions)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var phone = ApiStackFixture.NewPhone();
        var password = "test-" + Ids.New().ToString("N");
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var account = AdminUser.Create(PhoneNumber.Create(phone).Value, permissions, null, now).Value;
        account.SetPasswordHash(services.GetRequiredService<IPasswordHasher>().Hash(password), now);
        var db = services.GetRequiredService<IdentityDbContext>();
        db.AdminUsers.Add(account);
        await db.SaveChangesAsync(ct);

        var client = fx.Api.Client();
        try
        {
            using var challenge = await client.PostAsJsonAsync("/v1/admin/auth/otp/request", new { phone }, ct);
            challenge.StatusCode.ShouldBe(HttpStatusCode.OK);
            using var verify = await client.PostAsJsonAsync("/v1/admin/auth/verify",
                new { phone, password, code = ApiStackFixture.Code, deviceId = "payments-panel" }, ct);
            verify.StatusCode.ShouldBe(HttpStatusCode.OK);
            var token = (await OrderingTestData.JsonAsync(verify, ct)).GetProperty("accessToken").GetString();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return (client, account.Id);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }
}
