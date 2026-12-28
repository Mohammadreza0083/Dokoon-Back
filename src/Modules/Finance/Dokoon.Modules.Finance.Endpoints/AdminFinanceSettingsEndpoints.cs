using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Finance.Endpoints;

internal static class AdminFinanceSettingsEndpoints
{
    private static readonly IReadOnlyDictionary<string, int> ValidationStatus = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
    };

    public static void Map(IEndpointRouteBuilder v1)
    {
        var settings = v1.MapGroup("/admin/settings/finance")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(FinanceAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-finance")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        settings.MapGet("", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new GetAdminFinanceSettings(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<GlobalFinancePolicy>();

        settings.MapPut("", async (FinanceSettingsInput body, HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new UpdateAdminFinanceSettings(AccessClaims.UserIdOf(http.User), body,
                http.Connection.RemoteIpAddress?.ToString()), ct)).ToHttpResult(TypedResults.Ok, ValidationStatus))
            .RequireIdempotencyKey(AuthorizeMutation)
            .Produces<GlobalFinancePolicy>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);

        var faultCosts = v1.MapGroup("/admin/settings/fault-costs")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(FinanceAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-finance")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        faultCosts.MapGet("", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new GetAdminFaultCostSettings(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<FaultCostSettings>();

        faultCosts.MapPut("", async (FaultCostSettingsInput body, HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new UpdateAdminFaultCostSettings(AccessClaims.UserIdOf(http.User), body,
                http.Connection.RemoteIpAddress?.ToString()), ct)).ToHttpResult(TypedResults.Ok, ValidationStatus))
            .RequireIdempotencyKey(AuthorizeMutation)
            .Produces<FaultCostSettings>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);
    }

    private static ValueTask<Result<string>> AuthorizeMutation(EndpointFilterInvocationContext request)
        => request.GetArgument<ISender>(2).Send(new CheckAdminFinanceSettingsScope(
            AccessClaims.UserIdOf(request.HttpContext.User)), request.HttpContext.RequestAborted);
}
