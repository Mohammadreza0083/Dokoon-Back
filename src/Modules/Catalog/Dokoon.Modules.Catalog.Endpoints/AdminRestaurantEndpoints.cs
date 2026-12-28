using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Catalog.Application.Admin;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Catalog.Endpoints;

internal static class AdminRestaurantEndpoints
{
    private static readonly IReadOnlyDictionary<string, int> DeliveryStatusCodes = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
    };

    internal sealed record SuspensionInput(bool? Suspended, string? Reason, string? Password);
    internal sealed record ArchiveInput(string? Reason);
    internal sealed record ForceCloseInput(DateTimeOffset? Until, string? Reason);
    internal sealed record FinanceInput(decimal? CommissionRate, long? DebtCap, string? Reason, string? Password);

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/admin/finance-overrides", async (string? q, int? page, int? pageSize, ClaimsPrincipal user,
                ISender sender, CancellationToken ct)
            => (await sender.Send(new ListAdminFinanceOverrides(AccessClaims.UserIdOf(user), q, page ?? 1, pageSize ?? 20), ct))
                .ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(RestaurantAdminPolicy.Finance))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-finance")
            .Produces<AdminFinanceOverridePage>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        var root = v1.MapGroup("/admin/restaurants")
            .RequireAuthorization(AuthorizationPolicies.Admin)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-restaurants")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        var partners = root.MapGroup("").RequireAuthorization(PermissionPolicies.For(RestaurantAdminPolicy.Partners));

        partners.MapGet("", async (Guid? cityId, string? q, string? status, int? page, int? pageSize, ClaimsPrincipal user,
                ISender sender, CancellationToken ct)
            => (await sender.Send(new ListAdminRestaurantsQuery(AccessClaims.UserIdOf(user), cityId, status, q, page ?? 1,
                pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminRestaurantPage>();

        partners.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new GetAdminRestaurantQuery(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminRestaurantProfile>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        partners.MapGet("/{id:guid}/delivery", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new GetAdminRestaurantDelivery(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminRestaurantDelivery>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        partners.MapPut("/{id:guid}/delivery", async (Guid id, AdminRestaurantDeliveryInput body, HttpContext http, ISender sender,
                CancellationToken ct)
            => (await sender.Send(new SetAdminRestaurantDelivery(AccessClaims.UserIdOf(http.User), id, body,
                    http.Connection.RemoteIpAddress?.ToString()), ct)).ToHttpResult(TypedResults.Ok, DeliveryStatusCodes))
            .RequireIdempotencyKey(AuthorizeDeliveryMutation)
            .Produces<AdminRestaurantDelivery>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);

        partners.MapPut("/{id:guid}/suspension", async (Guid id, SuspensionInput body, ClaimsPrincipal user, ISender sender,
                CancellationToken ct)
            => (await sender.Send(new SuspendAdminRestaurantCommand(AccessClaims.UserIdOf(user), id, body.Suspended, body.Reason,
                body.Password), ct)).ToHttpResult(TypedResults.Ok))
            .AcceptIdempotencyKey()
            .Produces<AdminRestaurantProfile>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        partners.MapPost("/{id:guid}/archive", async (Guid id, ArchiveInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ArchiveAdminRestaurantCommand(AccessClaims.UserIdOf(user), id, body.Reason), ct))
                .ToHttpResult(TypedResults.NoContent))
            .AcceptIdempotencyKey()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        partners.MapPost("/{id:guid}/forced-closure", async (Guid id, ForceCloseInput body, ClaimsPrincipal user,
                ISender sender, CancellationToken ct)
            => (await sender.Send(new ForceCloseAdminRestaurantCommand(AccessClaims.UserIdOf(user), id, body.Until, body.Reason), ct))
                .ToHttpResult(TypedResults.NoContent))
            .AcceptIdempotencyKey()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        root.MapPut("/{id:guid}/finance-overrides", async (Guid id, FinanceInput body, ClaimsPrincipal user, ISender sender,
                CancellationToken ct)
            => (await sender.Send(new SetRestaurantFinanceCommand(AccessClaims.UserIdOf(user), id, body.CommissionRate, body.DebtCap,
                body.Reason, body.Password), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(PermissionPolicies.For(RestaurantAdminPolicy.Finance))
            .AcceptIdempotencyKey()
            .Produces<FinanceOverrides>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static ValueTask<Result<string>> AuthorizeDeliveryMutation(EndpointFilterInvocationContext request)
        => request.GetArgument<ISender>(3).Send(new CheckAdminRestaurantDeliveryScope(
            AccessClaims.UserIdOf(request.HttpContext.User), request.GetArgument<Guid>(0)), request.HttpContext.RequestAborted);
}
