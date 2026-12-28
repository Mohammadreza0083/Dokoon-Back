using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Geo.Application.Admin;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Geo.Endpoints;

internal static class AdminCitySettingsEndpoints
{
    private static readonly IReadOnlyDictionary<string, int> ValidationStatus = new Dictionary<string, int>
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
    };

    public static void Map(IEndpointRouteBuilder v1)
    {
        var settings = v1.MapGroup("/admin/city-settings")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(CityAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-cities")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        settings.MapGet("", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListAdminCitySettingsQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Read service city settings for global administrators")
            .Produces<AdminCityConfigurations>()
            .ExemptFromPaging("Global administrators edit the configured service city directory.");

        settings.MapPost("", async (AdminCitySettingsInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new CreateAdminCitySettingsCommand(AccessClaims.UserIdOf(user), body), ct))
                .ToHttpResult(created => TypedResults.Created($"/v1/admin/city-settings/{created.Id}", created), ValidationStatus))
            .RequireIdempotencyKey(AuthorizeAsync)
            .WithSummary("Create an inactive service city")
            .Produces<AdminCityConfiguration>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);

        settings.MapPut("/{id:guid}", async (Guid id, AdminCitySettingsInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new UpdateAdminCitySettingsCommand(AccessClaims.UserIdOf(user), id, body), ct))
                .ToHttpResult(TypedResults.Ok, ValidationStatus))
            .RequireIdempotencyKey(AuthorizeAsync)
            .WithSummary("Update a service city and its coverage")
            .Produces<AdminCityConfiguration>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status423Locked);
    }

    private static ValueTask<Result<string>> AuthorizeAsync(EndpointFilterInvocationContext invocation)
    {
        var http = invocation.HttpContext;
        var sender = http.RequestServices.GetRequiredService<ISender>();
        return sender.Send(new AuthorizeCitySettingsReplayQuery(AccessClaims.UserIdOf(http.User)), http.RequestAborted);
    }
}
