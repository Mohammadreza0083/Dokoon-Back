using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Customers.Application.Admin;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Customers.Endpoints;

internal static class AdminCustomerEndpoints
{
    private sealed record BlockBody(bool? Blocked, DateTimeOffset? BlockedUntil, string? Reason, string? Password);
    private sealed record DeletionBody(string? Reason, string? Password);

    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin/customers").WithTags("admin-customers")
            .RequireAuthorization(AuthorizationPolicies.Admin)
            .RequireRateLimiting(RateLimitPolicies.General);

        group.MapGet("", async (Guid? cityId, string? q, string? status, int? page, int? pageSize,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListAdminCustomersQuery(AccessClaims.UserIdOf(user), cityId, q, status,
                        page ?? 1, pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(PermissionPolicies.For(ListAdminCustomersQuery.RequiredPermission))
            .WithSummary("Search customers with masked mobile numbers")
            .Produces<AdminCustomerPage>().ProducesProblem(401).ProducesProblem(403).ProducesProblem(422).ProducesProblem(429);

        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetAdminCustomerQuery(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(PermissionPolicies.For(ListAdminCustomersQuery.RequiredPermission))
            .WithSummary("Read a customer profile and recent orders")
            .Produces<AdminCustomerProfile>().ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(429);

        group.MapGet("/{id:guid}/orders", async (Guid id, string? cursor, int? limit, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListAdminCustomerOrdersQuery(AccessClaims.UserIdOf(user), id, cursor, limit ?? 20), ct))
                    .ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(PermissionPolicies.For(ListAdminCustomersQuery.RequiredPermission))
            .WithSummary("List a customer's orders within the administrator's city scope")
            .Produces<AdminCustomerOrderPage>().ProducesProblem(401).ProducesProblem(403).ProducesProblem(404)
            .ProducesProblem(422).ProducesProblem(429);

        group.MapPut("/{id:guid}/block", async (Guid id, BlockBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ChangeCustomerBlockCommand(AccessClaims.UserIdOf(user), id, body.Blocked,
                        body.BlockedUntil, body.Reason ?? string.Empty, body.Password ?? string.Empty), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(PermissionPolicies.For(ChangeCustomerBlockCommand.RequiredPermission))
            .RequireIdempotencyKey(AuthorizeMutation)
            .WithSummary("Block or unblock a customer's future orders")
            .Produces<AdminCustomerProfile>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404)
            .ProducesProblem(409).ProducesProblem(422).ProducesProblem(429);

        group.MapPost("/{id:guid}/deletion-requests", async (Guid id, DeletionBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new RequestCustomerDeletionCommand(AccessClaims.UserIdOf(user), id, body.Reason ?? string.Empty,
                        body.Password ?? string.Empty), ct)).ToHttpResult(request => TypedResults.Json(request, statusCode: StatusCodes.Status202Accepted)))
            .RequireAuthorization(PermissionPolicies.For(ChangeCustomerBlockCommand.RequiredPermission))
            .RequireIdempotencyKey(AuthorizeMutation)
            .WithSummary("Record an auditable request to delete a customer account")
            .Produces<AdminCustomerDeletionRequest>(202).ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
            .ProducesProblem(404).ProducesProblem(409).ProducesProblem(422).ProducesProblem(429);
    }

    private static ValueTask<Result<string>> AuthorizeMutation(EndpointFilterInvocationContext request)
        => request.GetArgument<ISender>(3).Send(new CheckAdminCustomerMutationScope(
            AccessClaims.UserIdOf(request.HttpContext.User), request.GetArgument<Guid>(0)), request.HttpContext.RequestAborted);
}
