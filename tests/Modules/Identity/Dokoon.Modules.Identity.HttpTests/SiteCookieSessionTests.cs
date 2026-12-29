using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Dokoon.Modules.Identity.HttpTests;

/// <summary>
/// B-59 (KAN-75, frontend D-150 / contract note 43): the public site signs customers and restaurant
/// managers in with HttpOnly cookies and never sees a token. It says so with X-Loghmechi-Client; without
/// that header the Android apps keep their bearer tokens. CSRF is double submit: the server writes its
/// own user-bound antiforgery token into the readable lc_csrf cookie and checks it in X-CSRF-Token.
/// </summary>
public sealed class SiteCookieSessionTests(IdentityApiFixture fx) : IClassFixture<IdentityApiFixture>
{
    private const string SiteOrigin = "https://loghmechiapp.ir";
    private const string ClientHeader = "X-Loghmechi-Client";
    private const string CsrfHeader = "X-CSRF-Token";
    private const string CsrfCookie = "lc_csrf";
    private const string CustomerSession = "__Host-loghmechi_customer_session";
    private const string CustomerRefresh = "__Host-loghmechi_customer_refresh";
    private const string RestaurantSession = "__Host-loghmechi_restaurant_session";
    private const string RestaurantRefresh = "__Host-loghmechi_restaurant_refresh";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Surface(string Request, string Verify, string Refresh, string Logout, string Csrf, string Client, string Session, string RefreshCookie);

    private static readonly Surface Customer = new(
        "/v1/auth/otp/request", "/v1/auth/otp/verify", "/v1/auth/refresh", "/v1/auth/logout", "/v1/auth/csrf",
        "customer-web", CustomerSession, CustomerRefresh);

    private static readonly Surface Restaurant = new(
        "/v1/r/auth/otp/request", "/v1/r/auth/otp/verify", "/v1/r/auth/refresh", "/v1/r/auth/logout", "/v1/r/auth/csrf",
        "restaurant-web", RestaurantSession, RestaurantRefresh);

    private static Surface Of(string name) => name == "customer" ? Customer : Restaurant;

    private sealed record WebLogin(HttpClient Client, HttpResponseMessage Verify, string Session, string Refresh, string Csrf)
    {
        /// <summary>The Cookie header a browser would send back to the API.</summary>
        public string Cookies => $"{Session}; {Refresh}; {Csrf}; {Pair(Verify, "__Host-loghmechi_xsrf")}";

        public string CsrfValue => Uri.UnescapeDataString(Csrf[(CsrfCookie.Length + 1)..]);
    }

    private static string? SetCookie(HttpResponseMessage res, string name)
        => res.Headers.TryGetValues("Set-Cookie", out var all)
            ? all.FirstOrDefault(h => h.StartsWith(name + "=", StringComparison.Ordinal))
            : null;

    private static string Pair(HttpResponseMessage res, string name)
        => (SetCookie(res, name) ?? throw new InvalidOperationException($"no Set-Cookie for {name}")).Split(';')[0];

    private async Task<WebLogin> SignInFromSite(Surface s, string? phone = null)
    {
        var c = fx.Api.Client();
        phone ??= IdentityApiFixture.NewPhone();
        (await c.RequestCode(s.Request, phone)).IsSuccessStatusCode.ShouldBeTrue();
        using var verify = new HttpRequestMessage(HttpMethod.Post, s.Verify)
        {
            Content = JsonContent.Create(new { phone, code = IdentityApiFixture.Code }),
        };
        verify.Headers.Add(ClientHeader, s.Client);
        verify.Headers.Add("Origin", SiteOrigin);
        var res = await c.SendAsync(verify, Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        return new WebLogin(c, res, Pair(res, s.Session), Pair(res, s.RefreshCookie), Pair(res, CsrfCookie));
    }

    private static HttpRequestMessage Write(HttpMethod method, string path, string cookies, string? csrf, string origin = SiteOrigin, string client = "customer-web")
    {
        var req = new HttpRequestMessage(method, path) { Content = JsonContent.Create(new { }) };
        req.Headers.Add("Cookie", cookies);
        req.Headers.Add("Origin", origin);
        req.Headers.Add(ClientHeader, client);
        if (csrf is not null) req.Headers.Add(CsrfHeader, csrf);
        return req;
    }

    // ----- verify

    [Theory]
    [InlineData("customer")]
    [InlineData("restaurant")]
    public async Task A_site_sign_in_puts_the_session_in_httponly_cookies_and_no_token_in_the_body(string surface)
    {
        var s = Of(surface);
        var login = await SignInFromSite(s);

        var body = await login.Verify.Json();
        body.TryGetProperty("accessToken", out _).ShouldBeFalse();
        body.TryGetProperty("refreshToken", out _).ShouldBeFalse();
        foreach (var name in new[] { s.Session, s.RefreshCookie })
        {
            var cookie = SetCookie(login.Verify, name)!.ToLowerInvariant();
            cookie.ShouldContain("httponly");
            cookie.ShouldContain("secure");
            cookie.ShouldContain("samesite=strict");
            cookie.ShouldContain("path=/");
            cookie.ShouldNotContain("domain=");
        }
    }

    [Fact]
    public async Task The_customer_site_answer_keeps_the_rest_of_AuthResult()
    {
        var body = await (await SignInFromSite(Customer)).Verify.Json();

        body.GetProperty("isNewUser").GetBoolean().ShouldBeTrue();
        body.GetProperty("user").GetProperty("id").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task The_restaurant_site_answer_keeps_the_onboarding_status()
        => (await (await SignInFromSite(Restaurant)).Verify.Json()).GetProperty("status").GetString().ShouldBe("new");

    [Theory]
    [InlineData("customer")]
    [InlineData("restaurant")]
    public async Task The_csrf_cookie_is_readable_by_script_but_secure(string surface)
    {
        var login = await SignInFromSite(Of(surface));

        var cookie = SetCookie(login.Verify, CsrfCookie)!.ToLowerInvariant();
        cookie.ShouldNotContain("httponly");
        cookie.ShouldContain("secure");
        cookie.ShouldContain("samesite=strict");
        cookie.ShouldContain("path=/");
        login.CsrfValue.Length.ShouldBeGreaterThan(20);
    }

    [Fact]
    public async Task The_csrf_cookie_covers_the_site_domain_when_configured()
    {
        var api = fx.NewApi(new() { ["Identity:Web:CsrfCookieDomain"] = "loghmechiapp.ir" });
        var c = api.Client();
        var phone = IdentityApiFixture.NewPhone();
        await c.RequestCode(Customer.Request, phone);
        using var verify = new HttpRequestMessage(HttpMethod.Post, Customer.Verify)
        {
            Content = JsonContent.Create(new { phone, code = IdentityApiFixture.Code }),
        };
        verify.Headers.Add(ClientHeader, "customer-web");

        var res = await c.SendAsync(verify, Ct);

        SetCookie(res, CsrfCookie)!.ToLowerInvariant().ShouldContain("domain=loghmechiapp.ir");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("customer-android")]
    [InlineData("restaurant-web")] // the wrong surface for /auth: not the site's customer client
    public async Task Without_the_site_client_header_the_apps_keep_bearer_tokens(string? client)
    {
        var c = fx.Api.Client();
        var phone = IdentityApiFixture.NewPhone();
        await c.RequestCode(Customer.Request, phone);
        using var verify = new HttpRequestMessage(HttpMethod.Post, Customer.Verify)
        {
            Content = JsonContent.Create(new { phone, code = IdentityApiFixture.Code }),
        };
        if (client is not null) verify.Headers.Add(ClientHeader, client);

        var res = await c.SendAsync(verify, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await res.Json()).GetProperty("accessToken").GetString().ShouldNotBeNullOrEmpty();
        SetCookie(res, CustomerSession).ShouldBeNull();
        SetCookie(res, CsrfCookie).ShouldBeNull();
    }

    // ----- the cookie session authenticates its own surface only

    [Theory]
    [InlineData("customer")]
    [InlineData("restaurant")]
    public async Task The_session_cookie_signs_the_site_in_and_the_csrf_route_reissues_the_token(string surface)
    {
        var s = Of(surface);
        var login = await SignInFromSite(s);
        using var req = new HttpRequestMessage(HttpMethod.Get, s.Csrf);
        req.Headers.Add("Cookie", login.Session);

        var res = await login.Client.SendAsync(req, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await res.Json()).GetProperty("token").GetString().ShouldNotBeNullOrEmpty();
        SetCookie(res, CsrfCookie).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_customer_cookie_does_not_open_restaurant_routes_and_both_sessions_live_side_by_side()
    {
        var customer = await SignInFromSite(Customer);
        var restaurant = await SignInFromSite(Restaurant);

        using var crossed = new HttpRequestMessage(HttpMethod.Get, Restaurant.Csrf);
        crossed.Headers.Add("Cookie", customer.Session);
        (await customer.Client.SendAsync(crossed, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // One browser on loghmechiapp.ir holds both: each surface reads its own cookie.
        var both = $"{customer.Session}; {restaurant.Session}";
        using var asCustomer = new HttpRequestMessage(HttpMethod.Get, Customer.Csrf);
        asCustomer.Headers.Add("Cookie", both);
        (await customer.Client.SendAsync(asCustomer, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var asRestaurant = new HttpRequestMessage(HttpMethod.Get, Restaurant.Csrf);
        asRestaurant.Headers.Add("Cookie", both);
        (await customer.Client.SendAsync(asRestaurant, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ----- CSRF on writes

    [Fact]
    public async Task A_write_with_the_session_cookie_needs_the_csrf_header()
    {
        var login = await SignInFromSite(Customer);

        var res = await login.Client.SendAsync(Write(HttpMethod.Post, Customer.Logout, login.Cookies, csrf: null), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_csrf_header_from_another_users_cookie_is_refused()
    {
        var mine = await SignInFromSite(Customer);
        var theirs = await SignInFromSite(Customer);

        var res = await mine.Client.SendAsync(Write(HttpMethod.Post, Customer.Logout, mine.Cookies, theirs.CsrfValue), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_write_from_a_foreign_origin_is_refused_even_with_the_token()
    {
        var login = await SignInFromSite(Customer);

        var res = await login.Client.SendAsync(
            Write(HttpMethod.Post, Customer.Logout, login.Cookies, login.CsrfValue, origin: "https://evil.example"), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("customer")]
    [InlineData("restaurant")]
    public async Task Logout_with_the_csrf_token_ends_the_session_and_clears_all_three_cookies(string surface)
    {
        var s = Of(surface);
        var login = await SignInFromSite(s);

        var res = await login.Client.SendAsync(
            Write(HttpMethod.Post, s.Logout, login.Cookies, login.CsrfValue, client: s.Client), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        foreach (var name in new[] { s.Session, s.RefreshCookie, CsrfCookie })
        {
            SetCookie(res, name).ShouldNotBeNull();
            SetCookie(res, name)!.ShouldStartWith(name + "=;");
        }

        using var after = new HttpRequestMessage(HttpMethod.Get, s.Csrf);
        after.Headers.Add("Cookie", login.Session);
        (await login.Client.SendAsync(after, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ----- refresh from the cookie

    [Theory]
    [InlineData("customer")]
    [InlineData("restaurant")]
    public async Task A_site_refresh_reads_the_refresh_cookie_takes_no_body_and_rotates_all_cookies(string surface)
    {
        var s = Of(surface);
        var login = await SignInFromSite(s);
        using var req = new HttpRequestMessage(HttpMethod.Post, s.Refresh)
        {
            Content = new StringContent(string.Empty, MediaTypeHeaderValue.Parse("application/json")),
        };
        req.Headers.Add("Cookie", login.Refresh);
        req.Headers.Add("Origin", SiteOrigin);
        req.Headers.Add(ClientHeader, s.Client);

        var res = await login.Client.SendAsync(req, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Pair(res, s.RefreshCookie).ShouldNotBe(login.Refresh);
        Pair(res, s.Session).ShouldNotBe(login.Session);
        SetCookie(res, CsrfCookie).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_site_refresh_without_the_cookie_is_401_and_a_reused_one_signs_the_login_out()
    {
        var login = await SignInFromSite(Customer);

        async Task<HttpResponseMessage> Refresh(string? cookie)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Customer.Refresh) { Content = JsonContent.Create(new { }) };
            if (cookie is not null) req.Headers.Add("Cookie", cookie);
            req.Headers.Add("Origin", SiteOrigin);
            req.Headers.Add(ClientHeader, Customer.Client);
            return await login.Client.SendAsync(req, Ct);
        }

        (await Refresh(null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var first = await Refresh(login.Refresh);
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var rotated = Pair(first, CustomerRefresh);

        (await Refresh(login.Refresh)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized); // reuse: theft
        (await Refresh(rotated)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);       // whole login gone
    }

    [Fact]
    public async Task A_site_refresh_from_a_foreign_origin_is_refused()
    {
        var login = await SignInFromSite(Customer);
        using var req = new HttpRequestMessage(HttpMethod.Post, Customer.Refresh) { Content = JsonContent.Create(new { }) };
        req.Headers.Add("Cookie", login.Refresh);
        req.Headers.Add("Origin", "https://evil.example");
        req.Headers.Add(ClientHeader, Customer.Client);

        (await login.Client.SendAsync(req, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_app_refresh_with_a_body_token_still_answers_a_token_pair()
    {
        var c = fx.Api.Client();
        var signIn = await (await c.SignIn(Customer.Request, Customer.Verify, IdentityApiFixture.NewPhone())).Json();

        var res = await c.PostAsJsonAsync(Customer.Refresh, new { refreshToken = signIn.GetProperty("refreshToken").GetString() }, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await res.Json()).GetProperty("accessToken").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void The_courier_web_flow_uses_the_same_csrf_header_name()
        // Courier keeps its cookie names; only the header is shared with the site (one CSRF method).
        => Dokoon.BuildingBlocks.Web.Security.SessionCookie.CsrfHeader.ShouldBe(CsrfHeader);
}

