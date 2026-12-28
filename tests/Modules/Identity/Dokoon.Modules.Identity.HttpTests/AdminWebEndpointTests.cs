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
