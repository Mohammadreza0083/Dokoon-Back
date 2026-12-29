using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Identity.Application.Admins;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Identity.Endpoints;

/// <summary>Admin sign-in body: SMS code and password together.</summary>
public sealed record AdminVerifyBody(string? Phone, string? Code, string? Password, string? DeviceId);

/// <summary>First password of a new admin, with the setup token from the verify step.</summary>
public sealed record AdminSetPasswordBody(string? SetupToken, string? NewPassword, string? DeviceId);

/// <summary>Password change: a fresh SMS code and the current password.</summary>
public sealed record AdminChangePasswordBody(string? Code, string? CurrentPassword, string? NewPassword);

/// <summary>A session, or a setup token when the admin must set a password first.</summary>
public sealed record AdminSignInResponse(string? AccessToken, string? RefreshToken, int? ExpiresIn, string? SetupToken, IReadOnlyCollection<string> Permissions)
{
    /// <summary>Maps the command result.</summary>
    public static AdminSignInResponse From(AdminSignInResult r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new(r.Tokens?.AccessToken, r.Tokens?.RefreshToken, r.Tokens?.ExpiresInSec, r.SetupToken, r.Permissions);
    }
}

/// <summary>B-14 admin sign-in. Thin: bind, send one command, map the result.</summary>
internal static class AdminEndpoints
{
    private const string Tag = "admin-auth";

    public static void Map(IEndpointRouteBuilder v1)
    {
        var auth = v1.MapGroup("/admin/auth").WithTags(Tag);

        auth.MapPost("/otp/request", async (OtpRequestBody body, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(new RequestAdminOtpCommand(body.Phone ?? string.Empty, http.Connection.RemoteIpAddress?.ToString(), null), ct))
                    .ToHttpResult(r => TypedResults.Ok(OtpSentResponse.From(r))))
            .AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Otp)
            .WithSummary("Send an admin sign-in code (same answer for any number)");

        auth.MapPost("/verify", async (AdminVerifyBody body, ISender sender, CancellationToken ct)
                => (await sender.Send(new AdminSignInCommand(body.Phone ?? string.Empty, body.Code ?? string.Empty, body.Password, body.DeviceId), ct))
                    .ToHttpResult(r => TypedResults.Ok(AdminSignInResponse.From(r))))
            .AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Sign an admin in with the SMS code and the password");

        auth.MapPost("/password", async (AdminSetPasswordBody body, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(SetAdminPasswordCommand.ForClient(body.SetupToken ?? string.Empty, body.NewPassword ?? string.Empty,
                        body.DeviceId, SessionCookie.IsSiteClient(http.Request, http.Request.Headers[SessionCookie.ClientHeader].ToString())), ct))
                    .ToHttpResult(FirstPasswordResponse))
            .AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Set the first password with the one-time setup token; admin-web receives secure cookies")
            .Produces<AdminSignInResponse>().Produces<AdminWebProfile>().ProducesProblem(401).ProducesProblem(422).ProducesProblem(429);

        auth.MapPost("/password/change", async (AdminChangePasswordBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ChangeAdminPasswordCommand(
                        AccessClaims.UserIdOf(user), AccessClaims.SessionIdOf(user), body.Code ?? string.Empty,
                        body.CurrentPassword ?? string.Empty, body.NewPassword ?? string.Empty), ct))
                    .ToHttpResult(() => TypedResults.NoContent()))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.ActiveAdmin).RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Change the password; other sessions are signed out");
    }

    private static IResult FirstPasswordResponse(AdminSignInResult result)
        => result.BrowserProfile is { } profile
            ? SessionCookie.StartBrowserSession(result.Tokens!.AccessToken, result.Tokens.RefreshToken, TypedResults.Ok(profile))
            : TypedResults.Ok(AdminSignInResponse.From(result));
}
