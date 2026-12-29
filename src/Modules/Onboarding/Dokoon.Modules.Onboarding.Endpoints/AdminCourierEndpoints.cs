using System.Security.Claims;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Onboarding.Application.Admin;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Onboarding.Endpoints;

internal static class AdminCourierEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin/couriers")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminCourierPermissions.Review))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-couriers")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("", async (Guid? cityId, string? q, string? status, int? page, int? pageSize,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListAdminCouriers(AccessClaims.UserIdOf(user),
                    cityId, q, status, page ?? 1, pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("List city-scoped couriers")
            .Produces<AdminCourierPage>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/pending", async (Guid? cityId, int? page, int? pageSize,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListPendingCouriers(AccessClaims.UserIdOf(user),
                    cityId, page ?? 1, pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("List city-scoped courier applications awaiting review")
            .Produces<PendingCourierPage>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/document-expirations", async (string? cursor, int? limit, int? withinDays,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListCourierDocumentExpirations(AccessClaims.UserIdOf(user),
                    cursor, limit ?? 20, withinDays ?? 30), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("List city-scoped courier documents approaching expiry")
            .Produces<CursorPage<DocumentExpiration>>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetAdminCourier(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Read a city-scoped courier profile")
            .Produces<AdminCourierProfile>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{id:guid}/suspension", async (Guid id, CourierSuspensionInput input,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SuspendAdminCourier(AccessClaims.UserIdOf(user), id, input), ct))
                    .ToHttpResult(TypedResults.Ok))
            .RequireIdempotencyKey()
            .WithSummary("Suspend or reinstate a city-scoped courier")
            .Produces<AdminCourierProfile>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPut("/{id:guid}/review", async (Guid id, CourierReviewInput input,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ReviewIndependentCourier(AccessClaims.UserIdOf(user), id, input), ct)).ToHttpResult(TypedResults.NoContent))
            .RequireIdempotencyKey()
            .WithSummary("Approve or reject an independent courier application")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPut("/{id:guid}/documents/{documentId:guid}/review", async (Guid id, Guid documentId, CourierDocumentReviewInput input,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ReviewCourierDocument(AccessClaims.UserIdOf(user), id, documentId, input), ct))
                    .ToHttpResult(TypedResults.NoContent))
            .RequireIdempotencyKey()
            .WithSummary("Approve or reject a courier document and record its expiry")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("/admin/fleets", async (string? cursor, int? limit, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListAdminFleets(AccessClaims.UserIdOf(user),
                    cursor, limit ?? 20), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminCourierPermissions.ManageFleets))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-couriers")
            .WithSummary("List city-scoped fleets")
            .Produces<CursorPage<AdminFleetDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        v1.MapPost("/admin/fleets", async (AdminFleetInput input, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new CreateAdminFleet(AccessClaims.UserIdOf(user), input), ct))
                    .ToHttpResult(result => TypedResults.Created((string?)null, result)))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminCourierPermissions.ManageFleets))
            .RequireIdempotencyKey()
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-couriers")
            .WithSummary("Create a fleet and provision its manager")
            .Produces<AdminFleetDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        v1.MapPut("/admin/fleets/{id:guid}/commission", async (Guid id, FleetCommissionInput input,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new UpdateFleetCommission(AccessClaims.UserIdOf(user), id, input), ct))
                    .ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminCourierPermissions.ManageFleets))
            .RequireIdempotencyKey()
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-couriers")
            .WithSummary("Set the fleet commission override, or clear it")
            .Produces<AdminFleetDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        v1.MapPut("/admin/fleets/{id:guid}/suspension", async (Guid id, CourierSuspensionInput input,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SuspendAdminFleet(AccessClaims.UserIdOf(user), id, input), ct))
                    .ToHttpResult(TypedResults.NoContent))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminCourierPermissions.ManageFleets))
            .RequireIdempotencyKey()
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-couriers")
            .WithSummary("Suspend a city-scoped fleet or restore its operation")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
