using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Identity.Endpoints;

internal static class AdminAccountEndpoints
{
    private sealed record StatusBody(bool? Active, string? Reason, string? Password)
    {
        public override string ToString() => $"StatusBody {{ Active = {Active} }}";
    }

    private sealed record CreateBody(string? Name, string? Mobile, string? Email, string? Role, Guid? CityId, string? Reason, string? Password)
    {
        public override string ToString() => $"CreateBody {{ Role = {Role} }}";
    }

    private static readonly IReadOnlyDictionary<string, int> ValidationStatus = new Dictionary<string, int>
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
    };

    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin/admins").WithTags("admins")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminPermissions.AdminsManage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("", async (ClaimsPrincipal principal, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListAdminAccountsQuery(AccessClaims.UserIdOf(principal)), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("List the explicitly assigned admin panel accounts")
            .ExemptFromPaging("The admin contract returns the short directory of panel accounts as one list.")
            .Produces<AdminAccountList>();

        group.MapPost("", async (CreateBody body, HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new CreateAdminCommand(AccessClaims.UserIdOf(http.User), body.Name?.Trim() ?? string.Empty,
                body.Mobile ?? string.Empty, body.Email?.Trim() ?? string.Empty, body.Role ?? string.Empty, body.CityId,
                body.Reason?.Trim() ?? string.Empty, body.Password ?? string.Empty,
                http.Connection.RemoteIpAddress?.ToString() ?? string.Empty), ct))
                .ToHttpResult(account => TypedResults.Created($"/v1/admin/admins/{account.Id}", account), ValidationStatus))
            .RequireIdempotencyKey(AuthorizeChangeAsync)
            .WithSummary("Create an admin panel account and send its first sign-in code by SMS")
            .Produces<AdminAccount>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);

        group.MapPost("/{id:guid}/status", async (Guid id, StatusBody body, HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new SetAdminAccountStatusCommand(AccessClaims.UserIdOf(http.User), id,
                body.Active, body.Reason?.Trim() ?? string.Empty, body.Password ?? string.Empty,
                http.Connection.RemoteIpAddress?.ToString() ?? string.Empty), ct)).ToHttpResult(TypedResults.Ok, ValidationStatus))
            .RequireIdempotencyKey(AuthorizeChangeAsync)
            .WithSummary("Enable or disable an admin panel account")
            .Produces<AdminAccount>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);
    }

    private static async ValueTask<Result<string>> AuthorizeChangeAsync(EndpointFilterInvocationContext context)
    {
        var http = context.HttpContext;
        return await http.RequestServices.GetRequiredService<ISender>()
            .Send(new AuthorizeAdminAccountChangeQuery(AccessClaims.UserIdOf(http.User)), http.RequestAborted);
    }
}
