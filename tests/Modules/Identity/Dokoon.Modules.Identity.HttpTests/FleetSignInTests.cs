using System.Net;
using System.Net.Http.Json;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.HttpTests;

public sealed class FleetSignInTests(IdentityApiFixture fx) : IClassFixture<IdentityApiFixture>
{
    private const string Request = "/v1/f/auth/otp/request";
    private const string Verify = "/v1/f/auth/otp/verify";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_manager_receives_a_session_and_fleet_over_bearer_or_web_cookies(bool web)
    {
        var phone = IdentityApiFixture.NewPhone();
        var fleet = await CreateManagerAsync(phone);
        using var client = fx.Api.Client();
        if (web) client.DefaultRequestHeaders.Add("X-Loghmechi-Client", "fleet-web");
        using var requested = await client.RequestCode(Request, phone);
        requested.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var response = await client.PostAsJsonAsync(Verify, new { phone, code = IdentityApiFixture.Code }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Json();

        body.GetProperty("fleet").GetProperty("id").GetGuid().ShouldBe(fleet.Id);
        body.GetProperty("fleet").GetProperty("status").GetString().ShouldBe("active");
        if (web)
        {
            var cookies = response.Headers.GetValues("Set-Cookie").ToArray();
            var session = cookies.Single(cookie => cookie.StartsWith("__Host-loghmechi_fleet_session=", StringComparison.Ordinal));
            cookies.ShouldContain(cookie => cookie.StartsWith("__Host-loghmechi_fleet_refresh=", StringComparison.Ordinal));
            session.ShouldContain("secure", Case.Insensitive);
            session.ShouldContain("httponly", Case.Insensitive);
            client.DefaultRequestHeaders.Add("Cookie", session.Split(';')[0]);
            using var csrf = await client.GetAsync("/v1/f/auth/csrf", Ct);
            csrf.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await csrf.Json()).GetProperty("token").GetString().ShouldNotBeNullOrWhiteSpace();
        }
        else
        {
            body.GetProperty("accessToken").GetString().ShouldNotBeNullOrWhiteSpace();
            body.GetProperty("refreshToken").GetString().ShouldNotBeNullOrWhiteSpace();
            response.Headers.Contains("Set-Cookie").ShouldBeFalse();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_correct_code_does_not_grant_a_non_manager_a_session(bool web)
    {
        var phone = IdentityApiFixture.NewPhone();
        using var client = fx.Api.Client();
        if (web) client.DefaultRequestHeaders.Add("X-Loghmechi-Client", "fleet-web");
        using var requested = await client.RequestCode(Request, phone);
        requested.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var response = await client.PostAsJsonAsync(Verify, new { phone, code = IdentityApiFixture.Code }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var error = await response.Json();
        error.GetProperty("code").GetString().ShouldBe("NOT_FLEET_MANAGER");
        error.TryGetProperty("accessToken", out _).ShouldBeFalse();
        error.TryGetProperty("refreshToken", out _).ShouldBeFalse();
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }

    [Fact]
    public async Task A_wrong_code_returns_the_ordinary_invalid_code_response()
    {
        var phone = IdentityApiFixture.NewPhone();
        using var client = fx.Api.Client();
        using var requested = await client.RequestCode(Request, phone);
        requested.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var response = await client.PostAsJsonAsync(Verify, new { phone, code = "9999" }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Json()).GetProperty("code").GetString().ShouldBe("OTP_INVALID");
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }

    private async Task<Fleet> CreateManagerAsync(string phone)
    {
        var now = TimeProvider.System.GetUtcNow();
        await using var identity = IdentityDbContext.Create(fx.AppConnection);
        var user = User.Register(PhoneNumber.Create(phone).Value, now);
        identity.Users.Add(user);
        await identity.SaveChangesAsync(Ct);

        await using var onboarding = OnboardingDbContext.Create(fx.AppConnection);
        var fleet = Fleet.Create("Test Fleet", FleetType.Taxi, user.Id, now).Value;
        onboarding.Set<Fleet>().Add(fleet);
        await onboarding.SaveChangesAsync(Ct);
        return fleet;
    }
}
