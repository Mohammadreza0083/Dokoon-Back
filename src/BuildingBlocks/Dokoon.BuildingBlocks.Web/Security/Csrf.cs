using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.BuildingBlocks.Web.Security;

public static class SessionCookie
{
    public const string Name = "__Host-loghmechi_session";
    public const string CsrfCookie = "__Host-loghmechi_xsrf";
    public const string ReadableCsrfCookie = "lc_csrf";
    public const string CsrfHeader = "X-CSRF-Token";
    public const string ClientHeader = "X-Loghmechi-Client";
    public const string CustomerName = "__Host-loghmechi_customer_session";
    public const string RestaurantName = "__Host-loghmechi_restaurant_session";
    public const string CustomerRefreshName = "__Host-loghmechi_customer_refresh";
    public const string FleetName = "__Host-loghmechi_fleet_session";
    public const string AdminName = "__Host-loghmechi_admin_session";
    public const string AdminRefreshName = "__Host-loghmechi_admin_refresh";
    internal const string AdminRefreshCsrfName = "__Host-loghmechi_admin_refresh_xsrf";
    private static readonly TimeSpan AdminBrowserMaxAge = TimeSpan.FromHours(12);
    public const string FleetRefreshName = "__Host-loghmechi_fleet_refresh";

    /// <summary>Holds the refresh token of a browser client. Never readable by script.</summary>
    public const string RefreshName = "__Host-loghmechi_refresh";
    private const string RestaurantRefreshName = "__Host-loghmechi_restaurant_refresh";

    /// <summary>How long a browser keeps the session cookies: the refresh window of a login.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    /// <summary>Writes both session cookies: HttpOnly, Secure, SameSite=Strict, Path=/ (the __Host- rules).</summary>
    public static void Write(HttpResponse response, string accessToken, string refreshToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        var (session, refresh) = Names(response.HttpContext.Request.Path);
        var maxAge = session == AdminName ? AdminBrowserMaxAge : MaxAge;
        response.Cookies.Append(session, accessToken, Options(maxAge));
        response.Cookies.Append(refresh, refreshToken, Options(maxAge));
    }

    /// <summary>Expires both session cookies (logout).</summary>
    public static void Clear(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var (session, refresh) = Names(response.HttpContext.Request.Path);
        response.Cookies.Delete(session, Options(maxAge: null));
        response.Cookies.Delete(refresh, Options(maxAge: null));
    }

    public static void ClearBrowser(HttpResponse response)
    {
        Clear(response);
        response.Cookies.Delete(ReadableCsrfCookie, ReadableOptions(response.HttpContext));
        if (Names(response.HttpContext.Request.Path).Session == AdminName)
        {
            response.Cookies.Delete(AdminRefreshCsrfName, Options(maxAge: null));
        }
    }

    /// <summary>Sets the session and issues an antiforgery token for the caller it authenticates.</summary>
    public static IResult StartBrowserSession(string accessToken, string refreshToken, IResult response)
        => new BrowserSessionResult(accessToken, refreshToken, response);

    private sealed class BrowserSessionResult(string accessToken, string refreshToken, IResult response) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            var validator = httpContext.RequestServices.GetRequiredService<IAccessTokenValidator>();
            var principal = await validator.ValidateAsync(accessToken, httpContext.RequestAborted);
            if (principal is null)
            {
                await CommonErrors.Unauthorized.ToProblem().ExecuteAsync(httpContext);
                return;
            }

            httpContext.User = AccessClaims.CreatePrincipal(principal);
            Write(httpContext.Response, accessToken, refreshToken);
            IssueCsrfToken(httpContext, httpContext.RequestServices.GetRequiredService<IAntiforgery>());
            await response.ExecuteAsync(httpContext);
        }
    }

    public static bool AuthenticatedWithCookie(HttpContext context)
        => !context.Request.Headers.ContainsKey(Microsoft.Net.Http.Headers.HeaderNames.Authorization)
            && context.User.Identity?.IsAuthenticated == true && ReadAccess(context.Request) is not null;

    public static string? ReadRefresh(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Read(request, Names(request.Path).Refresh);
    }

    public static string? ReadAdminBrowserRefresh(HttpRequest request)
        => IsAdminBrowserRefresh(request) ? ReadRefresh(request) : null;

    internal static bool IsAdminBrowserRefresh(HttpRequest request)
        => string.Equals(request.Path.Value?.TrimEnd('/'), "/v1/admin/auth/refresh", StringComparison.OrdinalIgnoreCase)
            && IsSiteClient(request, request.Headers[ClientHeader].ToString());

    /// <summary>True when the request carries any credential, valid or not: a header, a session or a refresh cookie.</summary>
    internal static bool HasCredential(HttpRequest request)
        => request.Headers.ContainsKey(Microsoft.Net.Http.Headers.HeaderNames.Authorization)
            || ReadAccess(request) is not null || ReadRefresh(request) is not null;

    internal static string? ReadAccess(HttpRequest request) => Read(request, Names(request.Path).Session);

    private static string? Read(HttpRequest request, string name)
        => request.Cookies.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    private static (string Session, string Refresh) Names(PathString path)
        => path.StartsWithSegments("/v1/admin") ? (AdminName, AdminRefreshName)
            : path.StartsWithSegments("/v1/r") ? (RestaurantName, RestaurantRefreshName)
            : path.StartsWithSegments("/v1/f") ? (FleetName, FleetRefreshName)
            : path.StartsWithSegments("/v1") && !path.StartsWithSegments("/v1/c") ? (CustomerName, CustomerRefreshName)
            : (Name, RefreshName);

    /// <summary>True when the advertised browser client matches the sign-in surface.</summary>
    public static bool IsSiteClient(HttpRequest request, string? client)
        => request.Path.StartsWithSegments("/v1/admin/auth")
            ? string.Equals(client, "admin-web", StringComparison.Ordinal)
            : request.Path.StartsWithSegments("/v1/r/auth")
            ? string.Equals(client, "restaurant-web", StringComparison.Ordinal)
            : request.Path.StartsWithSegments("/v1/f/auth")
                ? string.Equals(client, "fleet-web", StringComparison.Ordinal)
                : request.Path.StartsWithSegments("/v1/auth") && string.Equals(client, "customer-web", StringComparison.Ordinal);

    /// <summary>
    /// True for the courier Android app, which keeps its tokens in the Keystore and gets them in the body.
    /// Every other courier client gets HttpOnly cookies only.
    /// </summary>
    public static bool IsCourierApp(string? client) => string.Equals(client, "courier-android", StringComparison.Ordinal);

    internal static bool IsCookieRefresh(HttpRequest request)
    {
        var path = request.Path.Value?.TrimEnd('/');
        return (string.Equals(path, "/v1/c/auth/refresh", StringComparison.OrdinalIgnoreCase)
                && !IsCourierApp(request.Headers[ClientHeader].ToString()))
            || ((string.Equals(path, "/v1/auth/refresh", StringComparison.OrdinalIgnoreCase)
                || string.Equals(path, "/v1/r/auth/refresh", StringComparison.OrdinalIgnoreCase)
                || string.Equals(path, "/v1/f/auth/refresh", StringComparison.OrdinalIgnoreCase))
                && IsSiteClient(request, request.Headers[ClientHeader].ToString()));
    }

    // __Host-: Secure, Path=/ and no Domain, so a sibling subdomain can neither read nor plant it.
    private static CookieOptions Options(TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        MaxAge = maxAge,
        IsEssential = true,
    };

    internal static string IssueCsrfToken(HttpContext context, IAntiforgery antiforgery)
    {
        var token = antiforgery.GetAndStoreTokens(context).RequestToken!;
        context.Response.Cookies.Append(ReadableCsrfCookie, token, ReadableOptions(context));
        if (Names(context.Request.Path).Session == AdminName)
        {
            context.Response.Cookies.Append(AdminRefreshCsrfName, token, Options(AdminBrowserMaxAge));
        }

        return token;
    }

    private static CookieOptions ReadableOptions(HttpContext context) => new()
    {
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        Domain = context.RequestServices.GetRequiredService<IOptions<WebCookieOptions>>().Value.CsrfCookieDomain,
        IsEssential = true,
    };

    public static IServiceCollection AddDokoonAntiforgery(this IServiceCollection services)
    {
        services.AddOptions<WebCookieOptions>()
            .BindConfiguration("Identity:Web")
            .Validate(options => options.CsrfCookieDomain is null
                || (Uri.CheckHostName(options.CsrfCookieDomain) == UriHostNameType.Dns
                    && options.CsrfCookieDomain.Contains('.', StringComparison.Ordinal)
                    && !options.CsrfCookieDomain.EndsWith('.')
                    && options.CsrfCookieDomain.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.')),
                "Identity:Web:CsrfCookieDomain must be a DNS domain.")
            .ValidateOnStart();
        return services.AddAntiforgery(options =>
        {
            options.HeaderName = CsrfHeader;
            options.Cookie.Name = CsrfCookie;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.Path = "/";
        });
    }

    internal sealed class WebCookieOptions
    {
        public string? CsrfCookieDomain { get; set; }
    }
}

/// <summary>
/// Marks an endpoint used by a native app, which has no browser origin: cookie-authorized writes are
/// guarded by the double-submit token instead of the origin and JSON rules.
/// The real protection is the required custom header (X-CSRF-Token) plus the CORS preflight that a
/// custom header forces: lc_csrf is a readable cookie and is not bound to the user, so a script that
/// can read it can replay it. SameSite=Strict keeps the session cookie off cross-site requests, and a
/// foreign Origin is still refused whenever the client sends one. Only courier-app routes
/// (/v1/c/*) may carry it; web clients (including the courier PWA) use the __Host- cookie + CSRF path.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class NativeClientCsrfAttribute : Attribute;

/// <summary>Allows multipart for the admin banner upload while keeping cookie-bound antiforgery.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AdminBannerMultipartCsrfAttribute : Attribute;

/// <summary>
/// CSRF protection for state-changing requests that a cookie gives authority to:
/// <list type="bullet">
/// <item>signed in by the session cookie: allow-listed Origin, JSON body and an antiforgery token
/// (bound to the signed-in user, fetched from the CSRF token route after sign-in);</item>
/// <item>carrying the refresh cookie: allow-listed Origin and JSON body. The caller is signed out at
/// that moment (its access token expired), so there is no user to bind a token to; SameSite=Strict,
/// the origin and the CORS preflight that JSON forces protect it.</item>
/// </list>
/// A session cookie that authenticates nobody gives no authority, so it is not checked: anonymous
/// routes behave as without it and protected routes already answered 401.
/// A request with an Authorization header is exempt because a browser never adds one by itself; the
/// authentication handler therefore ignores the session cookie whenever that header is present.
/// </summary>
public sealed partial class CookieCsrfFilter(
    IAntiforgery antiforgery, IConfiguration configuration, ILogger<CookieCsrfFilter> logger) : IEndpointFilter
{
    private static readonly Error AdminCsrfInvalid = new("CSRF_INVALID", "The request could not be verified.", ErrorKind.Forbidden);

    private enum Authority { None, Session, Refresh, AdminRefresh }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var http = context.HttpContext;

        var authority = CookieAuthority(http);
        if (authority == Authority.None)
        {
            return await next(context);
        }

        var reason = await FindProblemAsync(http, authority);
        if (reason is null)
        {
            return await next(context);
        }

        LogRefused(logger, reason, http.Request.Path.Value);
        return (http.Request.Path.StartsWithSegments("/v1/admin") ? AdminCsrfInvalid : CommonErrors.Forbidden).ToProblem();
    }

    private static Authority CookieAuthority(HttpContext context)
    {
        var request = context.Request;
        var unsafeMethod = HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method)
                           || HttpMethods.IsPatch(request.Method) || HttpMethods.IsDelete(request.Method);
        if (!unsafeMethod)
        {
            return Authority.None;
        }

        if (SessionCookie.IsAdminBrowserRefresh(request))
        {
            return SessionCookie.ReadRefresh(request) is not null ? Authority.AdminRefresh : Authority.None;
        }

        if (SessionCookie.IsCookieRefresh(request))
        {
            return SessionCookie.ReadRefresh(request) is not null ? Authority.Refresh : Authority.None;
        }

        if (request.Headers.ContainsKey(Microsoft.Net.Http.Headers.HeaderNames.Authorization))
        {
            return Authority.None;
        }

        if (SessionCookie.AuthenticatedWithCookie(context))
        {
            return Authority.Session;
        }

        return SessionCookie.ReadRefresh(request) is not null ? Authority.Refresh : Authority.None;
    }

    private async Task<string?> FindProblemAsync(HttpContext context, Authority authority)
    {
        var request = context.Request;
        var origin = request.Headers.Origin.ToString();
        var native = context.GetEndpoint()?.Metadata.GetMetadata<NativeClientCsrfAttribute>() is not null;

        // A browser always sends Origin on an unsafe cross-site request; a native app does not. Only
        // endpoints marked as native may omit it, and even they refuse a foreign origin when one is sent.
        var allowedOrigin = CorsSetup.AllowedOrigins(configuration).Contains(origin, StringComparer.OrdinalIgnoreCase);
        if ((!native && !allowedOrigin) || (native && origin.Length > 0 && !allowedOrigin))
        {
            return "origin not allowed";
        }

        var hasBody = request.ContentLength > 0 || !string.IsNullOrEmpty(request.ContentType);
        if (authority == Authority.AdminRefresh)
        {
            if (hasBody && !request.HasJsonContentType())
            {
                return "content type is not JSON";
            }

            var valid = SessionCookie.AuthenticatedWithCookie(context)
                ? await antiforgery.IsRequestValidAsync(context)
                : HasMatchingCsrfCookie(request, SessionCookie.AdminRefreshCsrfName);
            return valid ? null : "antiforgery token missing or invalid";
        }

        if (authority == Authority.Refresh)
        {
            if (hasBody && !request.HasJsonContentType())
            {
                return "content type is not JSON";
            }

            // A JSON content type is what forces the CORS preflight; without it the origin is the only guard.
            return request.HasJsonContentType() ? null : "content type is not JSON";
        }

        if (native)
        {
            // The native app has no browser origin and may send multipart: the token is the guard.
            return await IsTokenValidAsync(context) ? null : "antiforgery token missing or invalid";
        }

        var bannerMultipart = HttpMethods.IsPost(request.Method)
            && string.Equals(request.Path.Value, "/v1/admin/uploads/banner-image", StringComparison.OrdinalIgnoreCase)
            && context.GetEndpoint()?.Metadata.GetMetadata<AdminBannerMultipartCsrfAttribute>() is not null
            && request.HasFormContentType
            && request.ContentType?.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase) == true;
        if (bannerMultipart && !string.Equals(origin, configuration["Cors:AdminOrigin"] ?? "https://admin.loghmechiapp.ir",
            StringComparison.OrdinalIgnoreCase))
        {
            return "origin not allowed";
        }

        // Avoid parsing an upload to look for a form token when the required browser header is missing.
        if (bannerMultipart && string.IsNullOrEmpty(request.Headers[SessionCookie.CsrfHeader].ToString()))
        {
            return "antiforgery token missing or invalid";
        }

        if (hasBody && !request.HasJsonContentType() && !bannerMultipart)
        {
            return "content type is not JSON";
        }

        return await antiforgery.IsRequestValidAsync(context) ? null : "antiforgery token missing or invalid";
    }

    /// <summary>
    /// The browser path validates the signed, HttpOnly antiforgery cookie against the header. A native
    /// client may keep only the readable lc_csrf cookie (the token the CSRF route gave it), so then the
    /// header is compared to that cookie directly, in constant time.
    /// </summary>
    private async Task<bool> IsTokenValidAsync(HttpContext context)
    {
        if (context.Request.Cookies.ContainsKey(SessionCookie.CsrfCookie))
        {
            return await antiforgery.IsRequestValidAsync(context);
        }

        return HasMatchingCsrfCookie(context.Request, SessionCookie.ReadableCsrfCookie);
    }

    private static bool HasMatchingCsrfCookie(HttpRequest request, string cookieName)
    {
        var header = request.Headers[SessionCookie.CsrfHeader].ToString();
        var cookie = request.Cookies[cookieName];
        if (string.IsNullOrEmpty(header) || string.IsNullOrEmpty(cookie))
        {
            return false;
        }

        // Cookie values are percent-encoded by the cookie writer; the header carries the raw token.
        var decoded = Uri.UnescapeDataString(cookie);
        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(header), System.Text.Encoding.UTF8.GetBytes(decoded));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "CSRF validation failed: {Reason} on {Path}")]
    private static partial void LogRefused(ILogger logger, string reason, string? path);
}

public sealed record CsrfTokenResponse(string Token);

public static class CsrfTokenEndpoint
{
    /// <summary>
    /// Issues the antiforgery token of the signed-in browser user (and its cookie). Signed-in only: the
    /// token is bound to the user, so one fetched before sign-in would not validate afterwards.
    /// </summary>
    public static RouteHandlerBuilder MapCsrfToken(this IEndpointRouteBuilder routes, string pattern, string policy)
        => routes.MapGet(pattern, (IAntiforgery antiforgery, HttpContext context)
                => TypedResults.Ok(new CsrfTokenResponse(SessionCookie.IssueCsrfToken(context, antiforgery))))
            .RequireAuthorization(policy)
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .Produces<CsrfTokenResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
}
