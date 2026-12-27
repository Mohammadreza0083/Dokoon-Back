using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Onboarding.Application.Admin;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Onboarding.Endpoints;

internal static class AdminRegistrationEndpoints
{
    internal sealed record RegistrationDecisionInput(string? Decision, string? Reason);

    public static void Map(IEndpointRouteBuilder v1)
    {
        var registration = v1.MapGroup("/admin/registration-requests")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(RegistrationAdminPolicy.Review))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-partners")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        registration.MapGet("", async (Guid? cityId, string? kind, string? status, string? q, int? page,
                int? pageSize, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListRegistrationsQuery(AccessClaims.UserIdOf(user), cityId, kind, status ?? "PENDING",
                    q, page ?? 1, pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminRegistrationPage>();

        registration.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new GetRegistrationQuery(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminRegistrationDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        registration.MapPost("/{id:guid}/documents/{docKey}/view-url", async (Guid id, string docKey, ClaimsPrincipal user,
                ISender sender, CancellationToken ct)
            => (await sender.Send(new ViewRegistrationDocumentCommand(AccessClaims.UserIdOf(user), id, docKey), ct))
                .ToHttpResult(TypedResults.Ok))
            .Produces<RegistrationDocumentUrl>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        registration.MapPost("/{id:guid}/decision", async (Guid id, RegistrationDecisionInput body, ClaimsPrincipal user,
                ISender sender, CancellationToken ct)
            => (await sender.Send(new DecideRegistrationCommand(AccessClaims.UserIdOf(user), id, body.Decision, body.Reason), ct))
                .ToHttpResult(TypedResults.Ok))
            .RequireIdempotencyKey()
            .Produces<AdminRegistrationDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
