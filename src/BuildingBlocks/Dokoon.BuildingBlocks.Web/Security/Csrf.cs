using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Dokoon.BuildingBlocks.Web.Security;

public static class SessionCookie
{
    public const string Name = "__Host-dokoon_session";
    public const string CsrfCookie = "__Host-dokoon_xsrf";
    public const string CsrfHeader = "X-XSRF-TOKEN";

    /// <summary>Holds the refresh token of a browser client. Never readable by script.</summary>
    public const string RefreshName = "__Host-dokoon_refresh";

    /// <summary>How long a browser keeps the session cookies: the refresh window of a login.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    /// <summary>Writes both session cookies: HttpOnly, Secure, SameSite=Strict, Path=/ (the __Host- rules).</summary>
    public static void Write(HttpResponse response, string accessToken, string refreshToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Append(Name, accessToken, Options(MaxAge));
        response.Cookies.Append(RefreshName, refreshToken, Options(MaxAge));
    }

    /// <summary>Expires both session cookies (logout).</summary>
    public static void Clear(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Delete(Name, Options(maxAge: null));
        response.Cookies.Delete(RefreshName, Options(maxAge: null));
    }

    public static string? ReadRefresh(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Cookies.TryGetValue(RefreshName, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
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

    public static IServiceCollection AddDokoonAntiforgery(this IServiceCollection services)
        => services.AddAntiforgery(options =>
        {
            options.HeaderName = CsrfHeader;
            options.Cookie.Name = CsrfCookie;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.Path = "/";
        });
}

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
    private enum Authority { None, Session, Refresh }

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
        return CommonErrors.Forbidden.ToProblem();
    }

    private static Authority CookieAuthority(HttpContext context)
    {
        var request = context.Request;
        var unsafeMethod = HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method)
                           || HttpMethods.IsPatch(request.Method) || HttpMethods.IsDelete(request.Method);
        if (!unsafeMethod || request.Headers.ContainsKey(Microsoft.Net.Http.Headers.HeaderNames.Authorization))
        {
            return Authority.None;
        }

        if (request.Cookies.ContainsKey(SessionCookie.Name) && context.User.Identity?.IsAuthenticated == true)
        {
            return Authority.Session;
        }

        return request.Cookies.ContainsKey(SessionCookie.RefreshName) ? Authority.Refresh : Authority.None;
    }

    private async Task<string?> FindProblemAsync(HttpContext context, Authority authority)
    {
        var request = context.Request;
        var origin = request.Headers.Origin.ToString();
        if (!CorsSetup.AllowedOrigins(configuration).Contains(origin, StringComparer.OrdinalIgnoreCase))
        {
            return "origin not allowed";
        }

        var hasBody = request.ContentLength > 0 || !string.IsNullOrEmpty(request.ContentType);
        if (hasBody && !request.HasJsonContentType())
        {
            return "content type is not JSON";
        }

        if (authority == Authority.Refresh)
        {
            // A JSON content type is what forces the CORS preflight; without it the origin is the only guard.
            return request.HasJsonContentType() ? null : "content type is not JSON";
        }

        return await antiforgery.IsRequestValidAsync(context) ? null : "antiforgery token missing or invalid";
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
    public static RouteHandlerBuilder MapCsrfToken(this IEndpointRouteBuilder routes, string pattern)
        => routes.MapGet(pattern, (IAntiforgery antiforgery, HttpContext context)
                => TypedResults.Ok(new CsrfTokenResponse(antiforgery.GetAndStoreTokens(context).RequestToken!)))
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .Produces<CsrfTokenResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
}
