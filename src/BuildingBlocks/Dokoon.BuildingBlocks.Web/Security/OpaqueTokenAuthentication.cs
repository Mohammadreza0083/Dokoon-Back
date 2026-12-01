using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.BuildingBlocks.Web.Security;

public static class OpaqueTokenDefaults
{
    public const string Scheme = "OpaqueToken";
}

/// <summary>
/// Placeholder until the Identity module (E1) resolves sessions: nobody is ever authenticated,
/// so every endpoint that is not explicitly anonymous fails closed with 401.
/// </summary>
public sealed class OpaqueTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
}
