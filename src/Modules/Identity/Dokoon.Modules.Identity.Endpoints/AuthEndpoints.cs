using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Identity.Application.RefreshSession;
using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Application.RevokeSession;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.SignIn;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Identity.Endpoints;

/// <summary>
/// B-13 sign-in routes of the three apps. Thin: bind, send one command, map the result. The only
/// per-app differences are wire details fixed by each contract (status of a wrong code, cookies).
/// </summary>
internal static class AuthEndpoints
{
    private const string Tag = "auth";

    // The customer and restaurant contracts answer a wrong or expired code with 400; the courier one with 401.
    private static readonly Dictionary<string, int> BadRequestOtp = new(StringComparer.Ordinal)
    {
        ["OTP_INVALID"] = StatusCodes.Status400BadRequest,
        ["OTP_EXPIRED"] = StatusCodes.Status400BadRequest,
    };

    private static readonly Dictionary<string, int> UnauthorizedOtp = new(StringComparer.Ordinal)
    {
        ["OTP_INVALID"] = StatusCodes.Status401Unauthorized,
        ["OTP_EXPIRED"] = StatusCodes.Status401Unauthorized,
    };

    // The courier refresh takes no input but its cookie: a missing cookie is "not signed in".
    private static readonly Dictionary<string, int> MissingCookie = new(StringComparer.Ordinal)
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status401Unauthorized,
    };

    public static void Map(IEndpointRouteBuilder v1)
    {
        MapCustomer(v1.MapGroup("/auth").WithTags(Tag));
        MapRestaurant(v1.MapGroup("/r/auth").WithTags(Tag));
        MapCourier(v1.MapGroup("/c/auth").WithTags(Tag));
        MapFleet(v1.MapGroup("/f/auth").WithTags(Tag));
    }

    private static void MapCustomer(RouteGroupBuilder g)
    {
        g.MapPost("/otp/request", async (OtpRequestBody body, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(RequestCode(body, http), ct)).ToHttpResult(r => TypedResults.Ok(OtpSentResponse.From(r))))
            .AsOtpRequest("Send a sign-in code to a customer", StatusCodes.Status200OK, typeof(OtpSentResponse));

        g.MapPost("/otp/verify", async (OtpVerifyBody body, [FromHeader(Name = SessionCookie.ClientHeader)] string? client,
                HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(SignIn(body, ClientApp.Customer), ct))
                    .ToHttpResult(r => SiteOrBearer(http, client, r.Tokens,
                        () => TypedResults.Ok(new CustomerSiteSignInResponse(r.Tokens.ExpiresInSec, r.Tokens.IsNewUser,
                            new AuthUserResponse(r.Tokens.UserId.ToString(), r.Phone))),
                        () => TypedResults.Ok(AuthResultResponse.From(r))), BadRequestOtp))
            .AsOtpVerify("Sign a customer in with the code", typeof(AuthResultResponse), StatusCodes.Status400BadRequest);

        g.MapPost("/refresh", (RefreshBody? body, [FromHeader(Name = SessionCookie.ClientHeader)] string? client,
                HttpContext http, ISender sender, CancellationToken ct)
                => Refresh(body, client, http, ClientApp.Customer, sender, r => TypedResults.Ok(AuthResultResponse.From(r)), ct))
            .AsRefresh("Swap a customer refresh token for a new pair", typeof(AuthResultResponse));

        g.MapPost("/logout", Logout).AsLogout("Sign the customer out of this session")
            .RequireAuthorization(AuthorizationPolicies.Customer);
        g.MapCsrfToken("/csrf", AuthorizationPolicies.Customer).WithSummary("Antiforgery token for the signed-in customer");
    }

    private static void MapRestaurant(RouteGroupBuilder g)
    {
        g.MapPost("/otp/request", async (OtpRequestBody body, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(RequestCode(body, http), ct)).ToHttpResult(r => TypedResults.Ok(OtpSentResponse.From(r))))
            .AsOtpRequest("Send a sign-in code to a restaurant manager", StatusCodes.Status200OK, typeof(OtpSentResponse));

        g.MapPost("/otp/verify", async (OtpVerifyBody body, [FromHeader(Name = SessionCookie.ClientHeader)] string? client,
                HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(SignIn(body, ClientApp.Restaurant), ct))
                    .ToHttpResult(r => SiteOrBearer(http, client, r.Tokens,
                        () => TypedResults.Ok(new RestaurantSiteSignInResponse(r.PartnerStatus)),
                        () => TypedResults.Ok(RestaurantAuthResponse.From(r))), BadRequestOtp))
            .AsOtpVerify("Sign a restaurant manager in with the code", typeof(RestaurantAuthResponse), StatusCodes.Status400BadRequest);

        g.MapPost("/refresh", (RefreshBody? body, [FromHeader(Name = SessionCookie.ClientHeader)] string? client,
                HttpContext http, ISender sender, CancellationToken ct)
                => Refresh(body, client, http, ClientApp.Restaurant, sender, r => TypedResults.Ok(RestaurantAuthResponse.From(r)), ct))
            .AsRefresh("Swap a restaurant refresh token for a new pair", typeof(RestaurantAuthResponse));

        g.MapPost("/logout", Logout).AsLogout("Sign the restaurant manager out of this session")
            .RequireAuthorization(AuthorizationPolicies.Restaurant);
        g.MapCsrfToken("/csrf", AuthorizationPolicies.Restaurant).WithSummary("Antiforgery token for the signed-in restaurant manager");
    }

    private static void MapCourier(RouteGroupBuilder g)
    {
        g.MapPost("/otp", async (OtpRequestBody body, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(RequestCode(body, http), ct)).ToHttpResult(_ => TypedResults.NoContent()))
            .AsOtpRequest("Send a sign-in code to a courier", StatusCodes.Status204NoContent, null);

        g.MapPost("/verify", async (OtpVerifyBody body, [FromHeader(Name = SessionCookie.ClientHeader)] string? client,
                ISender sender, CancellationToken ct)
                => (await sender.Send(SignIn(body, ClientApp.Courier), ct))
                    .ToHttpResult(r => SessionCookie.IsCourierApp(client)
                        ? TypedResults.Ok(CourierMeResponse.WithTokens(r))
                        : BrowserSession(r.Tokens, TypedResults.Ok(CourierMeResponse.From(r))), UnauthorizedOtp))
            .AsOtpVerify(
                "Sign a courier in with the code; HttpOnly cookies, or tokens in the body for courier-android",
                typeof(CourierMeResponse), StatusCodes.Status401Unauthorized);

        g.MapPost("/refresh", async (RefreshBody? body, [FromHeader(Name = SessionCookie.ClientHeader)] string? client,
                HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(new RefreshSessionCommand(
                        (SessionCookie.IsCourierApp(client) ? body?.RefreshToken : SessionCookie.ReadRefresh(http.Request)) ?? string.Empty,
                        ClientApp.Courier), ct))
                    .ToHttpResult(r => SessionCookie.IsCourierApp(client)
                        ? TypedResults.Ok(new CourierRefreshResponse(r.AccessToken, r.RefreshToken, r.ExpiresInSec))
                        : BrowserSession(r, TypedResults.NoContent()), MissingCookie))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Renew the courier session from the refresh cookie, or from the body for courier-android")
            .WithDescription(
                "Reads the __Host-loghmechi_refresh cookie, rotates the pair and issues fresh cookies. "
                + "Needs an allow-listed Origin and a JSON content type (CSRF). A reused refresh token signs the whole login out. "
                + "With X-Loghmechi-Client: courier-android the token comes from the body and the new pair is returned in it.")
            .Produces<CourierRefreshResponse>()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        g.MapPost("/logout", Logout)
            .AsLogout("Sign the courier out and clear the session cookies")
            .RequireAuthorization(AuthorizationPolicies.Courier);

        g.MapCsrfToken("/csrf", AuthorizationPolicies.Courier)
            .WithSummary("Antiforgery token for the signed-in courier")
            .WithDescription(
                "Call after sign-in, with the session cookie. Send the token from lc_csrf in the X-CSRF-Token header "
                + "of every state-changing request that relies on the cookie.");
    }

    private static void MapFleet(RouteGroupBuilder g)
    {
        g.MapPost("/otp/request", async (OtpRequestBody body, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(RequestCode(body, http), ct)).ToHttpResult(_ => TypedResults.NoContent()))
            .AsOtpRequest("Send a sign-in code to a fleet manager", StatusCodes.Status204NoContent, null);

        g.MapPost("/otp/verify", async (OtpVerifyBody body, [FromHeader(Name = SessionCookie.ClientHeader)] string? client,
                HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(new FleetSignInCommand(body.Phone ?? string.Empty, body.Code ?? string.Empty, body.DeviceId), ct))
                    .ToHttpResult(r => SessionCookie.IsSiteClient(http.Request, client)
                        ? BrowserSession(r.Tokens, TypedResults.Ok(new FleetSignInResponse(FleetSummaryResponse.From(r.Fleet))))
                        : TypedResults.Ok(new FleetBearerSignInResponse(r.Tokens.AccessToken, r.Tokens.RefreshToken, FleetSummaryResponse.From(r.Fleet))),
                        BadRequestOtp))
            .AsOtpVerify("Sign a fleet manager in with the code", typeof(FleetBearerSignInResponse), StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        g.MapPost("/refresh", (RefreshBody? body, [FromHeader(Name = SessionCookie.ClientHeader)] string? client,
                HttpContext http, ISender sender, CancellationToken ct)
                => Refresh(body, client, http, ClientApp.FleetManager, sender,
                    r => TypedResults.Ok(new FleetRefreshResponse(r.AccessToken, r.RefreshToken)), ct))
            .AsRefresh("Swap a fleet refresh token for a new pair", typeof(FleetRefreshResponse));

        g.MapPost("/logout", Logout).AsLogout("Sign the fleet manager out of this session")
            .RequireAuthorization(AuthorizationPolicies.FleetManager);

        g.MapCsrfToken("/csrf", AuthorizationPolicies.FleetManager)
            .WithSummary("Antiforgery token for the signed-in fleet manager");
    }

    private static RequestOtpCommand RequestCode(OtpRequestBody body, HttpContext http)        // The address is the TCP peer after the trusted-proxy handling, used for throttling only.
        => new(body.Phone ?? string.Empty, http.Connection.RemoteIpAddress?.ToString(), null);

    private static SignInWithOtpCommand SignIn(OtpVerifyBody body, ClientApp app)
        => new(body.Phone ?? string.Empty, body.Code ?? string.Empty, body.DeviceId, app);

    private static IResult SiteOrBearer(HttpContext http, string? client, SessionTokens tokens, Func<IResult> site, Func<IResult> bearer)
        => SessionCookie.IsSiteClient(http.Request, client) ? BrowserSession(tokens, site()) : bearer();

    private static IResult BrowserSession(SessionTokens tokens, IResult response)
        => SessionCookie.StartBrowserSession(tokens.AccessToken, tokens.RefreshToken, response);

    private static async Task<IResult> Refresh(RefreshBody? body, string? client, HttpContext http,
        ClientApp app, ISender sender, Func<SessionTokens, IResult> bearer, CancellationToken ct)
    {
        if (SessionCookie.IsSiteClient(http.Request, client))
        {
            var cookie = SessionCookie.ReadRefresh(http.Request) ?? string.Empty;
            return (await sender.Send(new RefreshSessionCommand(cookie, app), ct))
                .ToHttpResult(tokens => BrowserSession(tokens, TypedResults.NoContent()), MissingCookie);
        }

        return body is null ? TypedResults.BadRequest()
            : (await sender.Send(new RefreshSessionCommand(body.RefreshToken ?? string.Empty, app), ct)).ToHttpResult(bearer);
    }

    private static async Task<IResult> Logout(ClaimsPrincipal user, HttpContext http, ISender sender, CancellationToken ct)
        => (await sender.Send(new RevokeSessionCommand(AccessClaims.SessionIdOf(user)), ct)).ToHttpResult(() =>
        {
            if (SessionCookie.AuthenticatedWithCookie(http))
            {
                SessionCookie.ClearBrowser(http.Response);
            }

            return TypedResults.NoContent();
        });

    private static RouteHandlerBuilder AsOtpRequest(this RouteHandlerBuilder b, string summary, int status, Type? response)
    {
        b.AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Otp)
            .WithSummary(summary)
            .WithDescription(
                "Sends a 4-digit code by SMS, valid for 2 minutes. A new code for the same number is possible after 60 seconds; "
                + "numbers, client addresses and devices are also throttled per hour (429 RATE_LIMITED).")
            .ProducesValidationProblem422()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        return response is null ? b.Produces(status) : b.Produces(status, response);
    }

    private static RouteHandlerBuilder AsOtpVerify(this RouteHandlerBuilder b, string summary, Type response, int wrongCodeStatus)
        => b.AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Otp)
            .WithSummary(summary)
            .WithDescription(
                "Checks the code and starts a session; the first sign-in of a number registers it. A wrong, expired or "
                + "unknown code answers OTP_INVALID; after 5 wrong codes the code is dead (429 OTP_TOO_MANY_ATTEMPTS). "
                + "A suspended account answers 403.")
            .Produces(StatusCodes.Status200OK, response)
            .ProducesProblem(wrongCodeStatus)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesValidationProblem422()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private static RouteHandlerBuilder AsRefresh(this RouteHandlerBuilder b, string summary, Type response)
        => b.AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary(summary)
            .WithDescription(
                "Refresh tokens are single use: each call returns a new pair and retires the old one. Presenting a "
                + "retired token again signs the whole login out (theft detection). Every failure answers 401.")
            .Produces(StatusCodes.Status200OK, response)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesValidationProblem422()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private static RouteHandlerBuilder AsLogout(this RouteHandlerBuilder b, string summary)
        => b.RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary(summary)
            .WithDescription("Revokes the current session at once; its access and refresh tokens stop working on the next request.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private static RouteHandlerBuilder ProducesValidationProblem422(this RouteHandlerBuilder b)
        => b.ProducesProblem(StatusCodes.Status422UnprocessableEntity);
}
