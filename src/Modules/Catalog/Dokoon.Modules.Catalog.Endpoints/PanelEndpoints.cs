using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.OpenApi;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Catalog.Application.Panel;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Catalog.Endpoints;

internal sealed class ManagedRestaurantRequirement : IAuthorizationRequirement
{
    public const string Policy = "catalog-managed-restaurant";
}

internal sealed class ManagedRestaurantAuthorization(IManagedRestaurants restaurants) : AuthorizationHandler<ManagedRestaurantRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, ManagedRestaurantRequirement requirement)
    {
        if (context.Resource is HttpContext http && context.User.HasClaim(AuthorizationPolicies.AudienceClaim, AuthorizationPolicies.Restaurant)
            && AccessClaims.UserIdOf(context.User) is var managerId && managerId != Guid.Empty
            && await restaurants.ExistsAsync(managerId, http.RequestAborted))
        {
            context.Succeed(requirement);
        }
    }
}

internal static class PanelEndpoints
{
    private sealed record AcceptTermsBody(string? Version);
    public static RouteGroupBuilder PanelGroup(IEndpointRouteBuilder v1)
        => v1.MapGroup("/r").WithTags("restaurant")
            .RequireAuthorization(AuthorizationPolicies.Restaurant, ManagedRestaurantRequirement.Policy)
            .RequireRateLimiting(RateLimitPolicies.General);

    public static void Map(IEndpointRouteBuilder v1)
    {
        var panel = PanelGroup(v1);
        panel.MapPost("/terms/accept", async (AcceptTermsBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new AcceptPanelTermsCommand(AccessClaims.UserIdOf(user), body.Version ?? string.Empty), ct))
                .ToHttpResult(TypedResults.Ok))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithSummary("Accept the current restaurant partner terms")
            .Produces<RestaurantProfileDto>()
            .ProducesProblem(401).ProducesProblem(403).ProducesProblem(409).ProducesProblem(422).ProducesProblem(429);

        panel.MapGet("/me", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetPanelProfileQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Read the manager's restaurant profile").Produces<RestaurantProfileDto>().WithStandardErrors();

        panel.MapPatch("/me", async (RestaurantProfileInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new UpdatePanelProfileCommand(AccessClaims.UserIdOf(user), body), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Update the manager's restaurant profile").Produces<RestaurantProfileDto>().WithStandardErrors()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        panel.MapPut("/open", async (RestaurantOpenInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SetRestaurantOpenCommand(AccessClaims.UserIdOf(user), body), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Set the restaurant's manual open switch").Produces<RestaurantOpenDto>().WithStandardErrors()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        panel.MapGet("/hours", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetRestaurantHoursQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Read the restaurant's weekly hours").Produces<RestaurantHourDto[]>().WithStandardErrors()
            .ExemptFromPaging("The weekly schedule always contains seven days.");

        panel.MapPut("/hours", async (RestaurantHourInput[] body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SetRestaurantHoursCommand(AccessClaims.UserIdOf(user), body), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Replace the restaurant's weekly hours").Produces<RestaurantHourDto[]>().WithStandardErrors()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        panel.MapGet("/settings", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetRestaurantSettingsQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Read the restaurant's order preferences").Produces<RestaurantSettingsDto>().WithStandardErrors();

        panel.MapPut("/settings", async (RestaurantSettingsInput body, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(new SetRestaurantSettingsCommand(AccessClaims.UserIdOf(http.User), body,
                    http.Connection.RemoteIpAddress?.ToString()), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Update cash, extras and preparation settings").Produces<RestaurantSettingsDto>().WithStandardErrors()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        panel.MapPut("/courier-availability", async (RestaurantCourierAvailabilityInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SetRestaurantCourierAvailabilityCommand(AccessClaims.UserIdOf(user), body), ct)).ToHttpResult(TypedResults.Ok))
            .RequireIdempotencyKey()
            .WithSummary("Set own courier availability until the next Tehran midnight")
            .Produces<RestaurantSettingsDto>().WithStandardErrors()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }
}
