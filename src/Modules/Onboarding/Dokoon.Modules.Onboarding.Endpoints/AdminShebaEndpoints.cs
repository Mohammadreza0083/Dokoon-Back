using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Onboarding.Application.Admin;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Onboarding.Endpoints;

internal static class AdminShebaEndpoints
{
    private static readonly Dictionary<string, int> Statuses = new(StringComparer.Ordinal)
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
    };

    private sealed record DecisionBody(string? Decision, string? Reason, string? Password)
    {
        public override string ToString() => nameof(DecisionBody);
    }

    public static void Map(IEndpointRouteBuilder v1)
    {
        var requests = v1.MapGroup("/admin/sheba-requests")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(RegistrationAdminPolicy.Review))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-partners")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        requests.MapGet("", async (string? status, int? page, int? pageSize, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListShebaRequestsQuery(AccessClaims.UserIdOf(user), status ?? "PENDING", page ?? 1,
                    pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok, Statuses))
            .WithSummary("List partner Sheba changes with masked accounts (super admin)")
            .Produces<AdminShebaRequestPage>();

        requests.MapPost("/{id:guid}/decision", async (Guid id, DecisionBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new DecideShebaRequestCommand(AccessClaims.UserIdOf(user), id, body.Decision ?? string.Empty,
                    body.Reason ?? string.Empty, body.Password ?? string.Empty), ct)).ToHttpResult(TypedResults.Ok, Statuses))
            .RequireIdempotencyKey(AuthorizeDecisionAsync)
            .WithSummary("Approve or reject a Sheba change (super admin, confirmed with the password)")
            .Produces<AdminShebaRequest>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);
    }

    private static ValueTask<Result<string>> AuthorizeDecisionAsync(EndpointFilterInvocationContext request)
        => request.GetArgument<ISender>(3).Send(
            new AuthorizeShebaDecisionQuery(AccessClaims.UserIdOf(request.HttpContext.User)), request.HttpContext.RequestAborted);
}
