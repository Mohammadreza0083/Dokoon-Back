using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class AdminGatewayEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string LegacyPath = "/v1/admin/payments/gateways";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_legacy_gateway_routes_are_gone_even_for_a_super_admin()
    {
        using var admin = await AdminClientAsync(fx.Api, AdminPermissions.PaymentsManage);
        using var list = await admin.GetAsync(LegacyPath, Ct);
        using var create = await admin.PostAsJsonAsync(LegacyPath, new { kind = "zibal", priority = 10 }, Ct);
        using var update = await admin.PatchAsJsonAsync($"{LegacyPath}/{Ids.New()}", new { priority = 11 }, Ct);
        using var delete = await admin.DeleteAsync($"{LegacyPath}/{Ids.New()}", Ct);

        new[] { list, create, update, delete }.ShouldAllBe(response => response.StatusCode == HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_customer_session_cannot_read_the_gateways()
    {
        using var customer = await fx.SignedInAsync();
        using var response = await customer.GetAsync("/v1/admin/gateways", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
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
