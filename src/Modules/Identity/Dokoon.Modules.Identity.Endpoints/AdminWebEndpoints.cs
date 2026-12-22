using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Application.RefreshSession;
using Dokoon.Modules.Identity.Application.RevokeSession;
using Dokoon.Modules.Identity.Application.SignIn;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Identity.Endpoints;

internal static class AdminWebEndpoints
{
    private sealed record LoginBody(string? Identifier, string? Password);
    private sealed record VerifyBody(string? ChallengeId, string? Code);
    private sealed record ResendBody(string? ChallengeId);
    private static readonly IReadOnlyDictionary<string, int> LoginStatus = new Dictionary<string, int>
    {
        ["LOCKED"] = StatusCodes.Status423Locked,
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
    };

    private static readonly IReadOnlyDictionary<string, int> RefreshStatus = new Dictionary<string, int>
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status401Unauthorized,
    };

    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin/auth").WithTags("admin-auth").RequireRateLimiting(RateLimitPolicies.Auth);

        group.MapPost("/login", async (LoginBody body, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(new BeginAdminWebLoginCommand(body.Identifier ?? string.Empty, body.Password ?? string.Empty,
                        http.Connection.RemoteIpAddress?.ToString()), ct)).ToHttpResult(TypedResults.Ok, LoginStatus))
            .AllowAnonymous()
            .WithSummary("Check admin credentials and send a browser sign-in challenge")
            .Produces<AdminWebChallenge>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(423).ProducesProblem(429);

        group.MapPost("/otp/verify", async (VerifyBody body, ISender sender, CancellationToken ct)
                => (await sender.Send(new VerifyAdminWebLoginCommand(body.ChallengeId ?? string.Empty, body.Code ?? string.Empty), ct))
                    .ToHttpResult(session => SessionCookie.StartBrowserSession(session.Tokens.AccessToken, session.Tokens.RefreshToken,
                        TypedResults.Ok(session.Profile)), LoginStatus))
            .AllowAnonymous()
            .WithSummary("Verify the browser challenge and issue secure admin cookies")
            .Produces<AdminWebProfile>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(423).ProducesProblem(429);

        group.MapPost("/otp/resend", async (ResendBody body, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(new ResendAdminWebLoginCommand(body.ChallengeId ?? string.Empty,
                        http.Connection.RemoteIpAddress?.ToString()), ct)).ToHttpResult(TypedResults.Ok, LoginStatus))
            .AllowAnonymous()
            .WithSummary("Replace an active browser sign-in challenge")
            .Produces<AdminWebChallenge>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(423).ProducesProblem(429);

        group.MapPost("/refresh", async (HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(new RefreshSessionCommand(SessionCookie.ReadAdminBrowserRefresh(http.Request) ?? string.Empty,
                        ClientApp.Admin), ct)).ToHttpResult(tokens => SessionCookie.StartBrowserSession(tokens.AccessToken,
                        tokens.RefreshToken, TypedResults.NoContent()), RefreshStatus))
            .AllowAnonymous()
            .WithSummary("Rotate the admin-only session cookies")
            .Produces(204).ProducesProblem(401).ProducesProblem(403).ProducesProblem(429);

        group.MapPost("/logout", async (ClaimsPrincipal user, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(new RevokeSessionCommand(AccessClaims.SessionIdOf(user)), ct)).ToHttpResult(() =>
                {
                    SessionCookie.ClearBrowser(http.Response);
                    return TypedResults.NoContent();
                }))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.ActiveAdmin)
            .WithSummary("Revoke the current admin session and clear its cookies")
            .Produces(204).ProducesProblem(401).ProducesProblem(403).ProducesProblem(429);

        v1.MapGet("/admin/me", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetAdminWebProfileQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.ActiveAdmin)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-auth")
            .WithSummary("Read the signed-in admin's explicitly assigned browser profile")
            .Produces<AdminWebProfile>().ProducesProblem(401).ProducesProblem(403).ProducesProblem(429);
    }
}
