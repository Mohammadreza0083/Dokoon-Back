using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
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
    public static void Write(HttpResponse response, string accessToken, string refreshToken) => throw new NotImplementedException();

    /// <summary>Expires both session cookies (logout).</summary>
    public static void Clear(HttpResponse response) => throw new NotImplementedException();

    public static string? ReadRefresh(HttpRequest request) => throw new NotImplementedException();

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
/// CSRF protection for cookie-authenticated, state-changing requests: allow-listed Origin, JSON body
/// and antiforgery token. A request with an Authorization header is exempt because a browser never adds
/// one by itself. The authentication handler (E1) must therefore ignore the session cookie whenever an
/// Authorization header is present.
/// </summary>
public sealed partial class CookieCsrfFilter(
    IAntiforgery antiforgery, IConfiguration configuration, ILogger<CookieCsrfFilter> logger) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var request = context.HttpContext.Request;

        if (!Applies(request))
        {
            return await next(context);
        }

        var reason = await FindProblemAsync(context.HttpContext);
        if (reason is null)
        {
            return await next(context);
        }

        LogRefused(logger, reason, request.Path.Value);
        return CommonErrors.Forbidden.ToProblem();
    }

    private static bool Applies(HttpRequest request)
    {
        var unsafeMethod = HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method)
                           || HttpMethods.IsPatch(request.Method) || HttpMethods.IsDelete(request.Method);
        return unsafeMethod
               && request.Cookies.ContainsKey(SessionCookie.Name)
               && !request.Headers.ContainsKey(Microsoft.Net.Http.Headers.HeaderNames.Authorization);
    }

    private async Task<string?> FindProblemAsync(HttpContext context)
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

        return await antiforgery.IsRequestValidAsync(context) ? null : "antiforgery token missing or invalid";
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "CSRF validation failed: {Reason} on {Path}")]
    private static partial void LogRefused(ILogger logger, string reason, string? path);
}
