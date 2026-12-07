using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Customers.Application.Devices;
using Dokoon.Modules.Customers.Application.Invite;
using Dokoon.Modules.Customers.Application.Me;
using Dokoon.Modules.Customers.Application.Settings;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Customers.Endpoints;

/// <summary>B-19. Thin: bind, send one message, map the result. Every route needs a customer session.</summary>
internal static class ProfileEndpoints
{
    private const string Tag = "profile";

    public sealed record UpdateMeBody(string? Name, string? ReferralCode, Guid? CityId);

    public sealed record SettingsBody(bool? NotifyOrders, bool? NotifyPromos, bool? NotifyNews);

    public sealed record DeviceBody(string? Channel, string? Token, string? Platform);

    public static void Map(IEndpointRouteBuilder v1)
    {
        var me = v1.MapGroup("/me")
            .RequireAuthorization(AuthorizationPolicies.Customer)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags(Tag);

        me.MapGet("", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetMeQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("The signed-in customer")
            .Produces<MeDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        me.MapPatch("", async (UpdateMeBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new UpdateMeCommand(AccessClaims.UserIdOf(user), body.Name, body.ReferralCode, body.CityId), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("Change name, city or set the referral code once")
            .Produces<MeDto>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        me.MapDelete("", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new DeleteAccountCommand(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(() => TypedResults.NoContent()))
            .WithSummary("Delete the account")
            .WithDescription("Soft delete: every session ends at once; personal data is anonymized after 30 days. Idempotent.")
            .Produces(StatusCodes.Status204NoContent);

        me.MapGet("/settings", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetSettingsQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Notification settings")
            .Produces<SettingsDto>();

        me.MapPut("/settings", async (SettingsBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new UpdateSettingsCommand(AccessClaims.UserIdOf(user), body.NotifyOrders, body.NotifyPromos, body.NotifyNews), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("Replace the notification settings")
            .Produces<SettingsDto>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        me.MapPost("/devices", async (DeviceBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new RegisterDeviceCommand(AccessClaims.UserIdOf(user), body.Channel ?? string.Empty, body.Token ?? string.Empty, body.Platform, AccessClaims.SessionIdOf(user)), ct))
                    .ToHttpResult(() => TypedResults.NoContent()))
            .RequireRateLimiting(RateLimitPolicies.RegisterDevice)
            .WithSummary("Register a push token")
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        me.MapGet("/invite", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetInviteQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("The customer's invite code, link and share text")
            .Produces<InviteDto>();
    }
}
