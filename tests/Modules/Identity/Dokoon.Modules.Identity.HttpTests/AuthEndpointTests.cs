using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dokoon.BuildingBlocks.Web.Security;

namespace Dokoon.Modules.Identity.HttpTests;

/// <summary>B-13: the sign-in routes of the customer, restaurant and courier apps, end to end.</summary>
public sealed class AuthEndpointTests(IdentityApiFixture fx) : IClassFixture<IdentityApiFixture>
{
    private const string AllowedOrigin = "https://courier.loghmechiapp.ir";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpRequestMessage Post(string path, object? body = null, string? bearer = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body ?? new { }) };
        if (bearer is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        return req;
    }

    private static async Task<string> Code(HttpResponseMessage res) => (await res.Json()).GetProperty("code").GetString()!;

    // ----- customer: /auth/*

    [Fact]
    public async Task Requesting_a_code_answers_with_the_resend_delay_and_the_code_length()
    {
        var res = await fx.Api.Client().RequestCode("/v1/auth/otp/request", IdentityApiFixture.NewPhone());

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await res.Json();
        body.GetProperty("resendAfterSec").GetInt32().ShouldBe(60);
        body.GetProperty("codeLength").GetInt32().ShouldBe(4);
    }

    [Fact]
    public async Task A_customer_signs_in_and_gets_tokens_and_their_user()
    {
        var phone = IdentityApiFixture.NewPhone();

        var res = await fx.Api.Client().SignIn("/v1/auth/otp/request", "/v1/auth/otp/verify", phone);

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await res.Json();
        body.GetProperty("accessToken").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetProperty("refreshToken").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetProperty("expiresInSec").GetInt32().ShouldBe(900);
        body.GetProperty("isNewUser").GetBoolean().ShouldBeTrue();
        body.GetProperty("user").GetProperty("phone").GetString().ShouldBe(phone);
        Guid.TryParse(body.GetProperty("user").GetProperty("id").GetString(), out _).ShouldBeTrue();
        res.Headers.Contains("Set-Cookie").ShouldBeFalse(); // the mobile app holds its tokens itself
    }

    [Fact]
    public async Task Logout_revokes_the_session_at_once()
    {
        var c = fx.Api.Client();
        var body = await (await c.SignIn("/v1/auth/otp/request", "/v1/auth/otp/verify", IdentityApiFixture.NewPhone())).Json();
        var access = body.GetProperty("accessToken").GetString()!;
        var refresh = body.GetProperty("refreshToken").GetString()!;

        (await c.SendAsync(Post("/v1/auth/logout", bearer: access), Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await c.SendAsync(Post("/v1/auth/logout", bearer: access), Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await c.SendAsync(Post("/v1/auth/refresh", new { refreshToken = refresh }), Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_needs_a_session()
    {
        var res = await fx.Api.Client().SendAsync(Post("/v1/auth/logout"), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Code(res)).ShouldBe("UNAUTHORIZED");
    }

    [Fact]
    public async Task Refresh_rotates_and_a_reused_refresh_token_kills_the_whole_login()
    {
        var c = fx.Api.Client();
        var first = await (await c.SignIn("/v1/auth/otp/request", "/v1/auth/otp/verify", IdentityApiFixture.NewPhone())).Json();
        var oldRefresh = first.GetProperty("refreshToken").GetString()!;

        var rotated = await c.SendAsync(Post("/v1/auth/refresh", new { refreshToken = oldRefresh }), Ct);
        rotated.StatusCode.ShouldBe(HttpStatusCode.OK);
        var second = await rotated.Json();
        second.GetProperty("refreshToken").GetString().ShouldNotBe(oldRefresh);
        second.GetProperty("isNewUser").GetBoolean().ShouldBeFalse();

        var reused = await c.SendAsync(Post("/v1/auth/refresh", new { refreshToken = oldRefresh }), Ct);
        reused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Code(reused)).ShouldBe("UNAUTHORIZED");

        // The thief's copy and the owner's new pair die together.
        (await c.SendAsync(Post("/v1/auth/logout", bearer: second.GetProperty("accessToken").GetString()), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("/v1/auth/otp/request", "/v1/auth/otp/verify", HttpStatusCode.BadRequest)]
    [InlineData("/v1/r/auth/otp/request", "/v1/r/auth/otp/verify", HttpStatusCode.BadRequest)]
    [InlineData("/v1/c/auth/otp", "/v1/c/auth/verify", HttpStatusCode.Unauthorized)]
    public async Task A_wrong_code_answers_with_the_status_of_each_contract(string request, string verify, HttpStatusCode status)
    {
        var res = await fx.Api.Client().SignIn(request, verify, IdentityApiFixture.NewPhone(), code: "0000");

        res.StatusCode.ShouldBe(status);
        (await Code(res)).ShouldBe("OTP_INVALID");
    }

    [Fact]
    public async Task A_phone_without_a_code_answers_like_a_wrong_code()
    {
        var res = await fx.Api.Client().PostAsJsonAsync("/v1/auth/otp/verify", new { phone = IdentityApiFixture.NewPhone(), code = "4821" }, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Code(res)).ShouldBe("OTP_INVALID");
    }

    [Fact]
    public async Task Invalid_input_is_422_with_field_details()
    {
        var c = fx.Api.Client();

        var request = await c.PostAsJsonAsync("/v1/auth/otp/request", new { phone = "" }, Ct);
        var verify = await c.PostAsJsonAsync("/v1/auth/otp/verify", new { phone = "09121234567", code = "12" }, Ct);

        request.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        verify.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var body = await verify.Json();
        body.GetProperty("code").GetString().ShouldBe("VALIDATION_FAILED");
        body.GetProperty("details").GetProperty("fields").EnumerateObject().ShouldContain(p => p.Name.Equals("code", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Malformed_json_is_400()
    {
        var res = await fx.Api.Client().PostAsync("/v1/auth/otp/request", new StringContent("{not json", Encoding.UTF8, "application/json"), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Code(res)).ShouldBe("BAD_REQUEST");
    }

    [Fact]
    public async Task Asking_for_a_second_code_too_soon_is_429()
    {
        var c = fx.Api.Client();
        var phone = IdentityApiFixture.NewPhone();
        (await c.RequestCode("/v1/auth/otp/request", phone)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var again = await c.RequestCode("/v1/auth/otp/request", phone);

        again.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await Code(again)).ShouldBe("RATE_LIMITED");
    }

    [Fact]
    public async Task The_otp_routes_have_a_tight_per_address_budget()
    {
        var api = fx.NewApi(new() { ["RateLimiting:Budgets:Otp"] = "2" });
        var c = api.Client();

        await c.RequestCode("/v1/auth/otp/request", IdentityApiFixture.NewPhone());
        await c.RequestCode("/v1/auth/otp/request", IdentityApiFixture.NewPhone());
        var third = await c.RequestCode("/v1/auth/otp/request", IdentityApiFixture.NewPhone());

        third.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        third.Headers.RetryAfter.ShouldNotBeNull();
        (await Code(third)).ShouldBe("RATE_LIMITED");
    }

    [Fact]
    public async Task Parallel_sign_ins_with_one_code_let_exactly_one_in_and_never_fail_with_500()
    {
        // Same code, same new number, at once: the consumed code and the unique phone are the guards.
        // The losers answer 409 (lost the race at commit), 400 (saw the code already used) or 429 (the
        // attempt gate refuses a consumed code).
        var c = fx.Api.Client();
        var phone = IdentityApiFixture.NewPhone();
        (await c.RequestCode("/v1/auth/otp/request", phone)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            c.PostAsJsonAsync("/v1/auth/otp/verify", new { phone, code = IdentityApiFixture.Code }, Ct)));

        results.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        results.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK || r.StatusCode == HttpStatusCode.Conflict
                                 || r.StatusCode == HttpStatusCode.BadRequest || r.StatusCode == HttpStatusCode.TooManyRequests);
        foreach (var conflict in results.Where(r => r.StatusCode == HttpStatusCode.Conflict)) (await Code(conflict)).ShouldBe("CONFLICT");
    }

    [Fact]
    public async Task Nothing_secret_reaches_the_logs()
    {
        var api = fx.NewApi();
        var c = api.Client();
        var phone = IdentityApiFixture.NewPhone();
        var body = await (await c.SignIn("/v1/auth/otp/request", "/v1/auth/otp/verify", phone)).Json();
        await c.SignIn("/v1/auth/otp/request", "/v1/auth/otp/verify", IdentityApiFixture.NewPhone(), code: "0000");
        await c.SendAsync(Post("/v1/auth/refresh", new { refreshToken = body.GetProperty("refreshToken").GetString() }), Ct);

        var everything = string.Join('\n', api.Logs.Events.Select(e => e.RenderMessage() + " " + string.Join(' ', e.Properties.Values)));
        everything.ShouldNotBeEmpty();
        everything.ShouldNotContain(phone);
        everything.ShouldNotContain(IdentityApiFixture.Code);
        everything.ShouldNotContain(body.GetProperty("accessToken").GetString()!);
        everything.ShouldNotContain(body.GetProperty("refreshToken").GetString()!);
    }

    // ----- restaurant: /r/auth/*

    [Fact]
    public async Task A_restaurant_manager_signs_in_and_sees_the_onboarding_status()
    {
        var c = fx.Api.Client();

        var res = await c.SignIn("/v1/r/auth/otp/request", "/v1/r/auth/otp/verify", IdentityApiFixture.NewPhone());

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await res.Json();
        body.GetProperty("accessToken").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetProperty("status").GetString().ShouldBe("new");

        var refreshed = await c.SendAsync(Post("/v1/r/auth/refresh", new { refreshToken = body.GetProperty("refreshToken").GetString() }), Ct);
        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.SendAsync(Post("/v1/r/auth/logout", bearer: (await refreshed.Json()).GetProperty("accessToken").GetString()), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_refresh_token_works_only_for_the_app_it_was_issued_to()
    {
        var c = fx.Api.Client();
        var customer = await (await c.SignIn("/v1/auth/otp/request", "/v1/auth/otp/verify", IdentityApiFixture.NewPhone())).Json();
        var refresh = customer.GetProperty("refreshToken").GetString();

        (await c.SendAsync(Post("/v1/r/auth/refresh", new { refreshToken = refresh }), Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await c.SendAsync(Post("/v1/auth/refresh", new { refreshToken = refresh }), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ----- courier: /c/auth/* (PWA, session in __Host- cookies)

    private static string CookieValue(HttpResponseMessage res, string name)
        => res.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith(name + "=", StringComparison.Ordinal)).Split(';')[0];

    [Fact]
    public async Task A_courier_gets_204_for_the_code_and_their_profile_with_session_cookies()
    {
        var c = fx.Api.Client();
        var phone = IdentityApiFixture.NewPhone();

        var request = await c.RequestCode("/v1/c/auth/otp", phone);
        request.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var res = await c.PostAsJsonAsync("/v1/c/auth/verify", new { phone, code = IdentityApiFixture.Code }, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await res.Json();
        body.GetProperty("phone").GetString().ShouldBe(phone);
        body.GetProperty("status").GetString().ShouldBe("new");
        body.GetProperty("docs").GetArrayLength().ShouldBe(0);
        body.TryGetProperty("accessToken", out _).ShouldBeFalse(); // script never sees a token
        body.TryGetProperty("refreshToken", out _).ShouldBeFalse();

        var cookies = res.Headers.GetValues("Set-Cookie").Select(h => h.ToLowerInvariant()).ToArray();
        foreach (var name in new[] { SessionCookie.Name, SessionCookie.RefreshName })
        {
            var cookie = cookies.Single(h => h.StartsWith(name.ToLowerInvariant() + "="));
            cookie.ShouldContain("httponly");
            cookie.ShouldContain("secure");
            cookie.ShouldContain("samesite=strict");
            cookie.ShouldContain("path=/");
        }
    }

    private async Task<(HttpClient Client, string Session, string Refresh)> CourierWithCookies()
    {
        var c = fx.Api.Client();
        var phone = IdentityApiFixture.NewPhone();
        await c.RequestCode("/v1/c/auth/otp", phone);
        var res = await c.PostAsJsonAsync("/v1/c/auth/verify", new { phone, code = IdentityApiFixture.Code }, Ct);
        return (c, CookieValue(res, SessionCookie.Name), CookieValue(res, SessionCookie.RefreshName));
    }

    private static async Task<(string Xsrf, string Token)> CsrfFor(HttpClient c, string cookies)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/v1/c/auth/csrf");
        req.Headers.Add("Cookie", cookies);
        var res = await c.SendAsync(req, Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (CookieValue(res, SessionCookie.CsrfCookie), (await res.Json()).GetProperty("token").GetString()!);
    }

    [Fact]
    public async Task A_courier_logs_out_with_the_cookie_and_the_csrf_token()
    {
        var (c, session, refresh) = await CourierWithCookies();
        var (xsrf, token) = await CsrfFor(c, $"{session}; {refresh}");
        var cookies = $"{session}; {refresh}; {xsrf}";

        var forged = Post("/v1/c/auth/logout");
        forged.Headers.Add("Cookie", cookies);
        forged.Headers.Add("Origin", AllowedOrigin);
        (await c.SendAsync(forged, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var logout = Post("/v1/c/auth/logout");
        logout.Headers.Add("Cookie", cookies);
        logout.Headers.Add("Origin", AllowedOrigin);
        logout.Headers.Add(SessionCookie.CsrfHeader, token);
        var res = await c.SendAsync(logout, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        res.Headers.GetValues("Set-Cookie").ShouldContain(h => h.StartsWith(SessionCookie.Name + "=;"));
        res.Headers.GetValues("Set-Cookie").ShouldContain(h => h.StartsWith(SessionCookie.RefreshName + "=;"));

        using var after = new HttpRequestMessage(HttpMethod.Get, "/v1/c/auth/csrf");
        after.Headers.Add("Cookie", session);
        (await c.SendAsync(after, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_courier_refreshes_with_the_refresh_cookie_from_an_allowed_origin()
    {
        var (c, _, refresh) = await CourierWithCookies();

        var foreign = Post("/v1/c/auth/refresh");
        foreign.Headers.Add("Cookie", refresh);
        foreign.Headers.Add("Origin", "https://evil.example");
        (await c.SendAsync(foreign, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var ok = Post("/v1/c/auth/refresh");
        ok.Headers.Add("Cookie", refresh);
        ok.Headers.Add("Origin", AllowedOrigin);
        var res = await c.SendAsync(ok, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        CookieValue(res, SessionCookie.RefreshName).ShouldNotBe(refresh);
        CookieValue(res, SessionCookie.Name).Length.ShouldBeGreaterThan(SessionCookie.Name.Length + 1);
    }

    [Fact]
    public async Task The_courier_android_app_gets_and_rotates_tokens_in_the_body_without_cookies()
    {
        var c = fx.Api.Client();
        c.DefaultRequestHeaders.Add(SessionCookie.ClientHeader, "courier-android");
        var phone = IdentityApiFixture.NewPhone();
        await c.RequestCode("/v1/c/auth/otp", phone);

        var res = await c.PostAsJsonAsync("/v1/c/auth/verify", new { phone, code = IdentityApiFixture.Code }, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        res.Headers.Contains("Set-Cookie").ShouldBeFalse();
        var signedIn = await res.Json();
        signedIn.GetProperty("status").GetString().ShouldBe("new");
        signedIn.GetProperty("expiresInSec").GetInt32().ShouldBeGreaterThan(0);
        var refresh = signedIn.GetProperty("refreshToken").GetString();

        var rotated = await c.PostAsJsonAsync("/v1/c/auth/refresh", new { refreshToken = refresh }, Ct);
        rotated.StatusCode.ShouldBe(HttpStatusCode.OK);
        rotated.Headers.Contains("Set-Cookie").ShouldBeFalse();
        var pair = await rotated.Json();
        pair.GetProperty("refreshToken").GetString().ShouldNotBe(refresh);

        using var authorized = new HttpRequestMessage(HttpMethod.Post, "/v1/c/auth/logout");
        authorized.Headers.Authorization = new AuthenticationHeaderValue("Bearer", pair.GetProperty("accessToken").GetString());
        (await c.SendAsync(authorized, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await c.PostAsJsonAsync("/v1/c/auth/refresh", new { refreshToken = refresh }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await c.PostAsJsonAsync("/v1/c/auth/refresh", new { }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_courier_refresh_without_the_cookie_is_401()
    {
        var req = Post("/v1/c/auth/refresh");
        req.Headers.Add("Origin", AllowedOrigin);

        (await fx.Api.Client().SendAsync(req, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_courier_session_cookie_is_ignored_when_a_bearer_header_is_present()
    {
        var (c, session, _) = await CourierWithCookies();
        using var req = new HttpRequestMessage(HttpMethod.Get, "/v1/c/auth/csrf");
        req.Headers.Add("Cookie", session);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-real-token");

        (await c.SendAsync(req, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
