using System.Net;
using System.Net.Http.Json;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Identity.HttpTests;

public sealed class AdminWebEndpointTests(IdentityApiFixture fixture) : IClassFixture<IdentityApiFixture>
{
    [Fact]
    public async Task First_password_setup_is_non_enumerating_and_creates_only_browser_cookies_after_otp()
    {
        var ct = TestContext.Current.CancellationToken;
        var phone = IdentityApiFixture.NewPhone();
        var unknown = IdentityApiFixture.NewPhone();
        var established = IdentityApiFixture.NewPhone();
        await using (var scope = fixture.Api.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
            var db = services.GetRequiredService<IdentityDbContext>();
            db.AdminUsers.Add(AdminUser.CreateForPanel(PhoneNumber.Create(phone).Value, "Fixture Operator",
                "new-" + Ids.New().ToString("N") + "@example.invalid", "super", null, Ids.New(), now).Value);
            var existing = AdminUser.Create(PhoneNumber.Create(established).Value, [AdminPermissions.UsersView], null, now).Value;
            existing.SetPasswordHash(services.GetRequiredService<IPasswordHasher>().Hash(Ids.New().ToString("N")), now);
            db.AdminUsers.Add(existing);
            await db.SaveChangesAsync(ct);
        }

        using var browser = fixture.Api.Client();
        browser.DefaultRequestHeaders.Add(SessionCookie.ClientHeader, "admin-web");
        var requestPath = "/v1/admin/auth/otp/request";
        using var first = await browser.PostAsJsonAsync(requestPath, new { phone }, ct);
        using var stranger = await browser.PostAsJsonAsync(requestPath, new { phone = unknown }, ct);
        using var older = await browser.PostAsJsonAsync(requestPath, new { phone = established }, ct);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        stranger.StatusCode.ShouldBe(HttpStatusCode.OK);
        older.StatusCode.ShouldBe(HttpStatusCode.OK);
        var strangerBody = (await stranger.Json()).GetRawText();
        (await first.Json()).GetRawText().ShouldBe(strangerBody);
        (await older.Json()).GetRawText().ShouldBe(strangerBody);
        first.Headers.Contains("Set-Cookie").ShouldBeFalse();

        var verifyPath = "/v1/admin/auth/verify";
        using var badCode = await browser.PostAsJsonAsync(verifyPath, new { phone, code = "0000" }, ct);
        using var unknownCode = await browser.PostAsJsonAsync(verifyPath, new { phone = unknown, code = "0000" }, ct);
        badCode.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        unknownCode.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await badCode.Json()).GetProperty("code").GetString().ShouldBe((await unknownCode.Json()).GetProperty("code").GetString());

        using var verified = await browser.PostAsJsonAsync(verifyPath, new { phone, code = IdentityApiFixture.Code }, ct);
        verified.StatusCode.ShouldBe(HttpStatusCode.OK);
        verified.Headers.Contains("Set-Cookie").ShouldBeFalse();
        var setup = await verified.Json();
        var token = setup.GetProperty("setupToken").GetString()!;
        string.IsNullOrEmpty(token).ShouldBeFalse();
        setup.GetProperty("accessToken").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        setup.GetProperty("refreshToken").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);

        var passwordPath = "/v1/admin/auth/password";
        var body = new { setupToken = token, newPassword = Ids.New().ToString("N") };
        using var set = await browser.PostAsJsonAsync(passwordPath, body, ct);
        set.StatusCode.ShouldBe(HttpStatusCode.OK);
        var profile = await set.Json();
        profile.GetProperty("role").GetString().ShouldBe("super");
        profile.TryGetProperty("accessToken", out _).ShouldBeFalse();
        profile.TryGetProperty("refreshToken", out _).ShouldBeFalse();
        profile.TryGetProperty("setupToken", out _).ShouldBeFalse();
        var cookies = set.Headers.GetValues("Set-Cookie").ToArray();
        cookies.Any(value => value.StartsWith(SessionCookie.AdminName + "=", StringComparison.Ordinal) &&
            value.Contains("httponly", StringComparison.OrdinalIgnoreCase) && value.Contains("secure", StringComparison.OrdinalIgnoreCase)).ShouldBeTrue();
        cookies.Any(value => value.StartsWith(SessionCookie.AdminRefreshName + "=", StringComparison.Ordinal)).ShouldBeTrue();
        cookies.Any(value => value.StartsWith(SessionCookie.ReadableCsrfCookie + "=", StringComparison.Ordinal)).ShouldBeTrue();
        using var getMe = new HttpRequestMessage(HttpMethod.Get, "/v1/admin/me");
        getMe.Headers.Add("Cookie", cookies.Single(value => value.StartsWith(SessionCookie.AdminName + "=", StringComparison.Ordinal)).Split(';', 2)[0]);
        using var me = await browser.SendAsync(getMe, ct);
        me.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var replay = await browser.PostAsJsonAsync(passwordPath, body, ct);
        replay.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        replay.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }

    [Fact]
    public async Task Browser_login_requires_an_assignment_and_uses_dedicated_cookies_after_the_otp()
    {
        var ct = TestContext.Current.CancellationToken;
        var phone = IdentityApiFixture.NewPhone();
        var password = Ids.New().ToString("N");
        Guid adminId;
        await using (var scope = fixture.Api.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
            var actor = AdminUser.Create(PhoneNumber.Create(phone).Value, [AdminPermissions.UsersView], null, now).Value;
            actor.SetPasswordHash(services.GetRequiredService<IPasswordHasher>().Hash(password), now);
            var identity = services.GetRequiredService<IdentityDbContext>();
            identity.AdminUsers.Add(actor);
            await identity.SaveChangesAsync(ct);
            adminId = actor.Id;
        }

        using var unassigned = fixture.Api.Client();
        using var denied = await unassigned.PostAsJsonAsync("/v1/admin/auth/login", new { identifier = phone, password }, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var prefix = $"AdminPanel:Assignments:{adminId:D}";
        const string email = "fixture-admin@example.invalid";
        var api = fixture.NewApi(new()
        {
            [$"{prefix}:Role"] = "super",
            [$"{prefix}:Name"] = "Fixture Admin",
            [$"{prefix}:Email"] = email,
        });
        using var browser = api.Client();
        browser.DefaultRequestHeaders.Add(SessionCookie.ClientHeader, "admin-web");
        using var begin = await browser.PostAsJsonAsync("/v1/admin/auth/login", new { identifier = email, password }, ct);
        begin.StatusCode.ShouldBe(HttpStatusCode.OK);
        var challenge = await begin.Json();
        challenge.GetProperty("codeLength").GetInt32().ShouldBe(OtpPolicy.AdminWebCodeLength);
        begin.Headers.Contains("Set-Cookie").ShouldBeFalse();

        var verifyPayload = new
        {
            challengeId = challenge.GetProperty("challengeId").GetGuid(),
            code = IdentityApiFixture.Code.PadLeft(OtpPolicy.AdminWebCodeLength, '0'),
        };
        using var verified = await browser.PostAsJsonAsync("/v1/admin/auth/otp/verify", verifyPayload, ct);
        verified.StatusCode.ShouldBe(HttpStatusCode.OK);
        var profile = await verified.Json();
        profile.GetProperty("role").GetString().ShouldBe("super");
        profile.GetProperty("email").GetString().ShouldBe(email);
        profile.TryGetProperty("accessToken", out _).ShouldBeFalse();
        var cookies = verified.Headers.GetValues("Set-Cookie").ToArray();
        cookies.ShouldContain(value => value.StartsWith(SessionCookie.AdminName + "=", StringComparison.Ordinal));
        cookies.ShouldContain(value => value.StartsWith(SessionCookie.AdminRefreshName + "=", StringComparison.Ordinal));
        cookies.ShouldNotContain(value => value.StartsWith(SessionCookie.CustomerName + "=", StringComparison.Ordinal));

        using var getMe = new HttpRequestMessage(HttpMethod.Get, "/v1/admin/me");
        var session = cookies.Single(value => value.StartsWith(SessionCookie.AdminName + "=", StringComparison.Ordinal));
        getMe.Headers.Add("Cookie", session.Split(';', 2)[0]);
        using var me = await browser.SendAsync(getMe, ct);
        me.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var repeated = await browser.PostAsJsonAsync("/v1/admin/auth/otp/verify", verifyPayload, ct);
        repeated.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var cookieHeader = string.Join("; ", cookies.Select(value => value.Split(';', 2)[0]));
        using var missingCsrf = new HttpRequestMessage(HttpMethod.Post, "/v1/admin/auth/refresh");
        missingCsrf.Headers.Add("Origin", "https://admin.loghmechiapp.ir");
        missingCsrf.Headers.Add("Cookie", cookieHeader);
        using var rejectedRefresh = await browser.SendAsync(missingCsrf, ct);
        rejectedRefresh.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/v1/admin/auth/refresh");
        refresh.Headers.Add("Origin", "https://admin.loghmechiapp.ir");
        refresh.Headers.Add("Cookie", string.Join("; ", cookies.Where(value => value != session).Select(value => value.Split(';', 2)[0])));
        var csrf = cookies.Single(value => value.StartsWith(SessionCookie.ReadableCsrfCookie + "=", StringComparison.Ordinal));
        var token = Uri.UnescapeDataString(csrf.Split(';', 2)[0].Split('=', 2)[1]);
        refresh.Headers.Add(SessionCookie.CsrfHeader, token);
        using var refreshed = await browser.SendAsync(refresh, ct);
        refreshed.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using (var scope = api.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var lockout = services.GetRequiredService<IAdminLockout>();
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
            for (var failure = 0; failure < AdminPasswordPolicy.MaxFailures; failure++)
            {
                await lockout.RecordFailureAsync(adminId, now, ct);
            }
        }

        using var badPassword = await browser.PostAsJsonAsync("/v1/admin/auth/login",
            new { identifier = email, password = Ids.New().ToString("N") }, ct);
        badPassword.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var locked = await browser.PostAsJsonAsync("/v1/admin/auth/login", new { identifier = email, password }, ct);
        locked.StatusCode.ShouldBe(HttpStatusCode.Locked);
        var problem = await locked.Json();
        problem.GetProperty("code").GetString().ShouldBe("LOCKED");
        problem.GetProperty("retryAfterSec").GetInt32().ShouldBeInRange(1, (int)AdminPasswordPolicy.LockDuration.TotalSeconds);
    }
}
