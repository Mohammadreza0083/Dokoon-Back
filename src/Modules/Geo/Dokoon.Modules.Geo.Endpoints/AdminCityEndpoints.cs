using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Geo.Application.Admin;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Geo.Endpoints;

internal static class AdminCityEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var cities = v1.MapGroup("/admin/cities")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.ActiveAdmin)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-cities")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        cities.MapGet("", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListAdminCitiesQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminCityDto[]>()
            .ExemptFromPaging("The administrator chooses from the configured service city directory.");

        cities.MapPut("/{id:guid}", async (Guid id, AdminCityInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new UpdateAdminCityCommand(AccessClaims.UserIdOf(user), id, body), ct))
                .ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(PermissionPolicies.For(CityAdminPolicy.Manage))
            .AcceptIdempotencyKey()
            .Produces<AdminCityWriteDto>()
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
    }
}
