using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class AdminGatewayEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Path = "/v1/admin/payments/gateways";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Admin_without_payments_manage_is_forbidden()
    {
        using var admin = await AdminClientAsync(fx.Api, AdminPermissions.UsersView);
        using var response = await admin.GetAsync(Path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_customer_session_is_forbidden()
    {
        using var customer = await fx.SignedInAsync();
        using var response = await customer.GetAsync(Path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Adding_a_gateway_creates_a_disabled_row_and_duplicate_kind_conflicts()
    {
        await ResetGatewaysAsync();
        using var admin = await AdminClientAsync(fx.Api, AdminPermissions.PaymentsManage);
        var added = await AddAsync(admin, "zibal", 20);
        added.GetProperty("kind").GetString().ShouldBe("zibal");
        added.GetProperty("enabled").GetBoolean().ShouldBeFalse();
        added.GetProperty("priority").GetInt32().ShouldBe(20);

        using var duplicate = await admin.PostAsJsonAsync(Path, new { kind = "zibal", priority = 5 }, Ct);

        await OrderingTestData.ErrorAsync(duplicate, HttpStatusCode.Conflict, "GATEWAY_EXISTS", Ct);
        await using var db = PaymentsDbContext.Create(fx.AppConnection);
        (await db.GatewaySettings.CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task An_unknown_gateway_kind_is_rejected()
    {
        using var admin = await AdminClientAsync(fx.Api, AdminPermissions.PaymentsManage);
        using var response = await admin.PostAsJsonAsync(Path, new { kind = "unknown", priority = 20 }, Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.UnprocessableEntity, "GATEWAY_KIND_UNKNOWN", Ct);
    }

    [Fact]
    public async Task An_unconfigured_gateway_cannot_be_enabled()
    {
        await ResetGatewaysAsync();
        await using var api = fx.CreatePaymentApi(new Dictionary<string, string?>
        {
            ["Payments:Gateways:Zibal:Merchant"] = string.Empty,
        });
        using var admin = await AdminClientAsync(api, AdminPermissions.PaymentsManage);
        var id = (await AddAsync(admin, "zibal", 10)).GetProperty("id").GetGuid();

        using var response = await admin.PatchAsJsonAsync($"{Path}/{id}", new { enabled = true }, Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.UnprocessableEntity, "GATEWAY_NOT_CONFIGURED", Ct);
    }

    [Fact]
    public async Task An_enabled_configured_gateway_is_available_and_cannot_be_deleted_until_disabled()
    {
        await ResetGatewaysAsync();
        var merchant = $"fixture-{Ids.New():N}";
        await using var api = fx.CreatePaymentApi(new Dictionary<string, string?>
        {
            ["Payments:Gateways:Zibal:Merchant"] = merchant,
        });
        using var admin = await AdminClientAsync(api, AdminPermissions.PaymentsManage);
        var id = (await AddAsync(admin, "zibal", 20)).GetProperty("id").GetGuid();
        var secondId = (await AddAsync(admin, "zarinpal", 10)).GetProperty("id").GetGuid();
        var route = $"{Path}/{id}";

        using var enable = await admin.PatchAsJsonAsync(route, new { enabled = true }, Ct);
        enable.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(enable, Ct)).GetProperty("enabled").GetBoolean().ShouldBeTrue();

        await using var scope = api.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<IPaymentMethods>().OnlineAvailableAsync(Ct)).ShouldBeTrue();

        using var list = await admin.GetAsync(Path, Ct);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        var listBody = await OrderingTestData.JsonAsync(list, Ct);
        listBody.GetRawText().ShouldNotContain(merchant);
        var entries = listBody.EnumerateArray().ToArray();
        entries.Select(row => row.GetProperty("id").GetGuid()).ShouldBe([secondId, id]);
        entries[1].GetProperty("configured").GetBoolean().ShouldBeTrue();
        entries[1].GetProperty("supportsRefund").GetBoolean().ShouldBeFalse();

        using var blocked = await admin.DeleteAsync(route, Ct);
        await OrderingTestData.ErrorAsync(blocked, HttpStatusCode.Conflict, "GATEWAY_ENABLED", Ct);

        using var disable = await admin.PatchAsJsonAsync(route, new { enabled = false }, Ct);
        disable.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var deleted = await admin.DeleteAsync(route, Ct);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using var identity = IdentityDbContext.Create(fx.AppConnection);
        (await identity.AuditEntries.CountAsync(row => row.TargetId == id.ToString(), Ct)).ShouldBe(4);
        (await identity.AuditEntries.CountAsync(row => row.TargetId == secondId.ToString(), Ct)).ShouldBe(1);
    }

    private async Task ResetGatewaysAsync()
    {
        await using var db = PaymentsDbContext.Create(fx.AppConnection);
        await db.GatewaySettings.ExecuteDeleteAsync(Ct);
    }

    private static async Task<JsonElement> AddAsync(HttpClient client, string kind, int priority)
    {
        using var response = await client.PostAsJsonAsync(Path, new { kind, priority }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await OrderingTestData.JsonAsync(response, Ct);
    }

    [Fact]
    public async Task Payment_permission_without_a_super_assignment_cannot_view_or_mutate_gateways()
    {
        using var admin = await AdminClientAsync(fx.Api, AdminPermissions.PaymentsManage, false);
        using var list = await admin.GetAsync(Path, Ct);
        list.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var create = await admin.PostAsJsonAsync(Path, new { kind = "zibal", priority = 10 }, Ct);
        create.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var update = await admin.PatchAsJsonAsync($"{Path}/{Guid.NewGuid()}", new { priority = 11 }, Ct);
        update.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var delete = await admin.DeleteAsync($"{Path}/{Guid.NewGuid()}", Ct);
        delete.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task<HttpClient> AdminClientAsync(StackApiFactory api, string permission, bool assignSuper = true)
    {
        await using var scope = api.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var phone = PhoneNumber.Create(ApiStackFixture.NewPhone()).Value;
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var account = AdminUser.Create(phone, [permission], null, clock.GetUtcNow()).Value;
        identity.AdminUsers.Add(account);
        if (assignSuper)
        {
            var options = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<AdminPanelOptions>>();
            options.Value.Assignments[account.Id.ToString()] = new AdminPanelAssignment
            {
                Role = "super",
                Name = "Test operator",
                Email = $"{account.Id:N}@example.test"
            };
        }
        var session = await scope.ServiceProvider.GetRequiredService<SessionIssuer>().IssueAsync(phone, Audience.Admin, null, Ct);
        await identity.SaveChangesAsync(Ct);
        var client = api.Client();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Value.AccessToken);
        return client;
    }
}
