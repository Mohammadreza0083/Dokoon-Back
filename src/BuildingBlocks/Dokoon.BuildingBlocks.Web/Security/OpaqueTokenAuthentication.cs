using System.Security.Claims;
using System.Text.Encodings.Web;
using Dokoon.BuildingBlocks.Application.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Dokoon.BuildingBlocks.Web.Security;

public static class OpaqueTokenDefaults
{
    public const string Scheme = "OpaqueToken";
    public const string BearerPrefix = "Bearer ";
}

/// <summary>The claims every authenticated request carries. Never a token.</summary>
public static class AccessClaims
{
    public const string Subject = "sub";
    public const string SessionId = "sid";

    internal static ClaimsPrincipal CreatePrincipal(AccessPrincipal principal)
        => new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, principal.UserId.ToString()),
            new Claim(Subject, principal.UserId.ToString()),
            new Claim(AuthorizationPolicies.AudienceClaim, principal.Audience),
            new Claim(SessionId, principal.SessionId.ToString()),
        ], OpaqueTokenDefaults.Scheme));

    /// <returns>The user id of an authenticated caller, or <see cref="Guid.Empty"/> when there is none.</returns>
    public static Guid UserIdOf(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Guid.TryParse(user.FindFirst(Subject)?.Value, out var id) ? id : Guid.Empty;
    }

    /// <returns>The session of an authenticated caller, or <see cref="Guid.Empty"/> when there is none.</returns>
    public static Guid SessionIdOf(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Guid.TryParse(user.FindFirst(SessionId)?.Value, out var id) ? id : Guid.Empty;
    }
}

/// <summary>
/// Authenticates opaque access tokens through <see cref="IAccessTokenValidator"/>, which the Identity module provides.
/// The token comes from the Authorization header, or from the session cookie when there is no such header at all.
/// A request that carries an Authorization header never falls back to the cookie: only the cookie is sent
/// automatically by a browser, so an explicit header is the sign that the caller is not a browser form (CSRF).
/// </summary>
public sealed class OpaqueTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = ReadToken();
        var validator = Context.RequestServices.GetService<IAccessTokenValidator>();
        if (token is null || validator is null)
        {
            return AuthenticateResult.NoResult();
        }

        var principal = await validator.ValidateAsync(token, Context.RequestAborted);
        if (principal is null)
        {
            // The message never includes the token.
            return AuthenticateResult.Fail("The access token is not valid.");
        }

        return AuthenticateResult.Success(new AuthenticationTicket(AccessClaims.CreatePrincipal(principal), Scheme.Name));
    }

    private string? ReadToken()
    {
        var header = Request.Headers[HeaderNames.Authorization].ToString();
        if (Request.Headers.ContainsKey(HeaderNames.Authorization))
        {
            // Any other scheme (Basic, ...) is not ours and must not make the cookie count either.
            return header.StartsWith(OpaqueTokenDefaults.BearerPrefix, StringComparison.OrdinalIgnoreCase)
                ? header[OpaqueTokenDefaults.BearerPrefix.Length..].Trim()
                : null;
        }

        return SessionCookie.ReadAccess(Request);
    }
}
