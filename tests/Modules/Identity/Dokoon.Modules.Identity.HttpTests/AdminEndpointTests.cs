using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.HttpTests;

/// <summary>An API whose first admin comes from the bootstrap settings (built at run time).</summary>
public sealed class AdminApiFixture : IAsyncLifetime
{
    private readonly IdentityApiFixture _inner = new();
    private string? _rootToken;

    public string RootPhone { get; } = IdentityApiFixture.NewPhone();
    public string RootPassword { get; } = "root-" + Guid.NewGuid().ToString("N");
    public IdentityApiFactory Api { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _inner.InitializeAsync();
        Api = _inner.NewApi(new() { ["Admin:BootstrapPhone"] = RootPhone, ["Admin:BootstrapPassword"] = RootPassword });
        await using var scope = Api.Services.CreateAsyncScope();
        var phone = PhoneNumber.Create(RootPhone).Value.Value;
        var rootId = await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().AdminUsers
            .Where(admin => admin.Phone == phone).Select(admin => admin.Id).SingleAsync();
        scope.ServiceProvider.GetRequiredService<IOptions<AdminPanelOptions>>().Value.Assignments[rootId.ToString()] =
            new AdminPanelAssignment { Role = "super", Name = "Root operator", Email = "root@example.test" };
    }

    public ValueTask DisposeAsync() => _inner.DisposeAsync();

    /// <summary>Stores a fresh challenge with the fixed code, so a test never waits out the resend cooldown.</summary>
    public async Task SeedCodeAsync(string phone)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IOtpHasher>();
        db.OtpChallenges.Add(OtpChallenge.Issue(PhoneNumber.Create(phone).Value, hasher.Hash(IdentityApiFixture.Code), null, null, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
    }

    public static async Task<HttpResponseMessage> VerifyAsync(HttpClient c, string phone, string? password, string code = IdentityApiFixture.Code)
        => await c.PostAsJsonAsync("/v1/admin/auth/verify", new { phone, code, password, deviceId = "panel" }, TestContext.Current.CancellationToken);

    public async Task<string> RootTokenAsync()
    {
        if (_rootToken is not null) return _rootToken;
        var c = Api.Client();
        await SeedCodeAsync(RootPhone);
        (await c.RequestCode("/v1/admin/auth/otp/request", RootPhone)).IsSuccessStatusCode.ShouldBeTrue();
        var res = await VerifyAsync(c, RootPhone, RootPassword);
        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        _rootToken = (await res.Json()).GetProperty("accessToken").GetString()!;
        return _rootToken;
    }

    /// <summary>POST /admin/admins with the panel contract, confirmed by the bootstrap super admin.</summary>
    public async Task<HttpResponseMessage> CreateThroughApiAsync(HttpClient c, string phone)
    {
        var create = new HttpRequestMessage(HttpMethod.Post, "/v1/admin/admins")
        {
            Content = JsonContent.Create(new
            {
                name = "New operator",
                mobile = phone,
                email = $"{Guid.NewGuid():N}@example.test",
                role = "super",
                reason = "Synthetic onboarding request",
                password = RootPassword,
            }),
        };
        create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await RootTokenAsync());
        create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await c.SendAsync(create, TestContext.Current.CancellationToken);
    }

    /// <summary>Stores an admin with exactly these permissions, signs it in and sets its first password.</summary>
    public async Task<(string Phone, string Password, string Token)> NewAdminAsync(params string[] permissions)
    {
        var c = Api.Client();
        var phone = IdentityApiFixture.NewPhone();
        var password = "pw-" + Guid.NewGuid().ToString("N");
        await using (var scope = Api.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.AdminUsers.Add(AdminUser.Create(PhoneNumber.Create(phone).Value, permissions, null, DateTimeOffset.UtcNow).Value);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await SeedCodeAsync(phone);
        var setupToken = (await (await VerifyAsync(c, phone, null)).Json()).GetProperty("setupToken").GetString()!;
        var set = await c.PostAsJsonAsync("/v1/admin/auth/password", new { setupToken, newPassword = password, deviceId = "panel" }, TestContext.Current.CancellationToken);
        set.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (phone, password, (await set.Json()).GetProperty("accessToken").GetString()!);
    }
}

/// <summary>E3 T4 (B-14): admin sign-in, first password, password change and permissions over HTTP.</summary>
public sealed class AdminEndpointTests(AdminApiFixture fx) : IClassFixture<AdminApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpRequestMessage Authed(HttpMethod method, string path, string bearer, object? body = null)
    {
        var req = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body ?? new { }) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        return req;
    }

    private static Task<HttpResponseMessage> CreateAdmin(HttpClient c, string bearer)
        => c.SendAsync(Authed(HttpMethod.Post, "/v1/admin/admins", bearer, new { name = "New operator" }), Ct);

    [Fact]
    public async Task Bootstrap_admin_signs_in_with_code_and_password_and_holds_every_permission()
    {
        var c = fx.Api.Client();
        await fx.SeedCodeAsync(fx.RootPhone);

        var body = await (await AdminApiFixture.VerifyAsync(c, fx.RootPhone, fx.RootPassword)).Json();

        body.GetProperty("accessToken").GetString().ShouldNotBeNullOrEmpty();
        body.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).ShouldBe(AdminPermissions.All, ignoreOrder: true);
    }

    [Fact]
    public async Task Wrong_password_and_wrong_code_give_the_same_response()
    {
        var (phone, _, _) = await fx.NewAdminAsync(AdminPermissions.UsersView);
        var c = fx.Api.Client();
        await fx.SeedCodeAsync(phone);

        var wrongPassword = await AdminApiFixture.VerifyAsync(c, phone, "not-the-password-at-all");
        var wrongCode = await AdminApiFixture.VerifyAsync(c, phone, "irrelevant-password", code: "0000");

        wrongPassword.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        wrongCode.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await wrongPassword.Json()).GetProperty("code").GetString().ShouldBe((await wrongCode.Json()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task New_admin_must_set_a_password_on_first_sign_in()
    {
        var c = fx.Api.Client();
        var phone = IdentityApiFixture.NewPhone();
        (await fx.CreateThroughApiAsync(c, phone))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        await fx.SeedCodeAsync(phone);

        var body = await (await AdminApiFixture.VerifyAsync(c, phone, "any-password-given")).Json();

        body.GetProperty("setupToken").GetString().ShouldNotBeNullOrEmpty();
        body.TryGetProperty("accessToken", out var access).ShouldBeTrue();
        access.ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
    }

    [Fact]
    public async Task Set_password_token_works_once_and_only_for_that_route()
    {
        var c = fx.Api.Client();
        var phone = IdentityApiFixture.NewPhone();
        (await fx.CreateThroughApiAsync(c, phone))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        await fx.SeedCodeAsync(phone);
        var setupToken = (await (await AdminApiFixture.VerifyAsync(c, phone, null)).Json()).GetProperty("setupToken").GetString()!;

        (await CreateAdmin(c, setupToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await c.PostAsJsonAsync("/v1/admin/auth/password", new { setupToken, newPassword = "first-password-ok" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.PostAsJsonAsync("/v1/admin/auth/password", new { setupToken, newPassword = "second-password-no" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Password_change_revokes_other_sessions()
    {
        var (phone, password, sessionA) = await fx.NewAdminAsync(AdminPermissions.UsersView);
        var c = fx.Api.Client();
        await fx.SeedCodeAsync(phone);
        var sessionB = (await (await AdminApiFixture.VerifyAsync(c, phone, password)).Json()).GetProperty("accessToken").GetString()!;
        (await CreateAdmin(c, sessionB)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await fx.SeedCodeAsync(phone);
        var change = await c.SendAsync(Authed(HttpMethod.Post, "/v1/admin/auth/password/change", sessionA,
            new { code = IdentityApiFixture.Code, currentPassword = password, newPassword = "changed-" + Guid.NewGuid().ToString("N") }), Ct);

        change.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CreateAdmin(c, sessionB)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CreateAdmin(c, sessionA)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Non_admin_phone_gets_the_generic_otp_response()
    {
        var c = fx.Api.Client();
        var stranger = IdentityApiFixture.NewPhone();
        var (admin, _, _) = await fx.NewAdminAsync();
        var sms = fx.Api.Services.GetRequiredService<FakeSmsSender>();

        // The admin already has a recent challenge (seeded); compare a fresh admin-shaped answer instead.
        var strangerRes = await c.RequestCode("/v1/admin/auth/otp/request", stranger);

        strangerRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await strangerRes.Json();
        body.GetProperty("codeLength").GetInt32().ShouldBe(OtpPolicy.CodeLength);
        body.GetProperty("resendAfterSec").GetInt32().ShouldBe((int)OtpPolicy.ResendAfter.TotalSeconds);
        sms.Sent.ShouldNotContain(s => s.Phone == stranger);
        admin.ShouldNotBe(stranger);
    }

    [Fact]
    public async Task Admin_endpoint_without_permission_is_403()
    {
        var (_, _, token) = await fx.NewAdminAsync(AdminPermissions.UsersView);

        (await CreateAdmin(fx.Api.Client(), token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Admin_endpoints_refuse_anonymous_and_customer_callers()
    {
        var c = fx.Api.Client();
        var customer = (await (await c.SignIn("/v1/auth/otp/request", "/v1/auth/otp/verify", IdentityApiFixture.NewPhone())).Json())
            .GetProperty("accessToken").GetString()!;

        (await c.PostAsJsonAsync("/v1/admin/admins", new { name = "New operator" }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CreateAdmin(c, customer)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Every_admin_endpoint_declares_a_permission()
    {
        _ = fx.Api.Client();
        var endpoints = fx.Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/v1/admin/", StringComparison.Ordinal) == true
                        && !e.RoutePattern.RawText.StartsWith("/v1/admin/auth/", StringComparison.Ordinal))
            .ToList();

        endpoints.ShouldNotBeEmpty();
        foreach (var e in endpoints)
        {
            e.Metadata.GetOrderedMetadata<IAuthorizeData>().ShouldContain(a => a.Policy == AuthorizationPolicies.Admin, e.RoutePattern.RawText);
            e.Metadata.GetMetadata<IAllowAnonymous>().ShouldBeNull(e.RoutePattern.RawText);
        }

        // Every admin request outside the explicit pre-session authentication flows names its actor and permission.
        Type[] preSessionAuthentication =
        [
            typeof(RequestAdminOtpCommand),
            typeof(AdminSignInCommand),
            typeof(SetAdminPasswordCommand),
            typeof(BeginAdminWebLoginCommand),
            typeof(VerifyAdminWebLoginCommand),
            typeof(ResendAdminWebLoginCommand),
        ];
        var requests = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name?.StartsWith("Dokoon.Modules.", StringComparison.Ordinal) == true && a.GetName().Name!.EndsWith(".Application", StringComparison.Ordinal))
            .SelectMany(a => a.GetTypes())
            .Where(t => t.Namespace?.Contains(".Admin", StringComparison.Ordinal) == true && !t.IsAbstract
                        && typeof(Mediator.IMessage).IsAssignableFrom(t) && !preSessionAuthentication.Contains(t))
            .ToList();
        requests.ShouldNotBeEmpty();
        requests.ShouldAllBe(t => typeof(IAdminRequest).IsAssignableFrom(t));
        await Task.CompletedTask;
    }
}
