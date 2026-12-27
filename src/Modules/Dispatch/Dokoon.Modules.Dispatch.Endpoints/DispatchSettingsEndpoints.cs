using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Dispatch.Application.Settings;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Dispatch.Endpoints;

internal static class DispatchSettingsEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var settings = v1.MapGroup("/admin/settings/dispatch")
            .RequireAuthorization(AuthorizationPolicies.Admin)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-dispatch")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        settings.MapGet("", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetDispatchSettings(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(PermissionPolicies.For(DispatchSettingsPermissions.Read))
            .WithSummary("Read the active courier wave policy")
            .Produces<DispatchSettingsDto>();

        settings.MapPut("", async (DispatchSettingsInput input, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SaveDispatchSettings(AccessClaims.UserIdOf(user), input), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(PermissionPolicies.For(DispatchSettingsPermissions.Write))
            .RequireIdempotencyKey()
            .WithSummary("Publish an audited courier wave policy revision")
            .Produces<DispatchSettingsDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status423Locked);
    }
}
