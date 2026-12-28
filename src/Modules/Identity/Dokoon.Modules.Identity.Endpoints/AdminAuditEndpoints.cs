using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Identity.Endpoints;

internal static class AdminAuditEndpoints
{
    private const string AuditPermission = "audit.view";
    private sealed record ExportReceipt(string? List, Guid? CityId, int? Rows, IReadOnlyDictionary<string, string?>? Filters);
    private static readonly IReadOnlyDictionary<string, int> ValidationStatus = new Dictionary<string, int>
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
    };

    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin/audit").WithTags("admin-audit")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.ActiveAdmin)
            .RequireRateLimiting(RateLimitPolicies.General)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("", async (string? actor, string? action, DateOnly? from, DateOnly? to, int? page, int? pageSize,
                ClaimsPrincipal principal, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListAdminAuditQuery(AccessClaims.UserIdOf(principal), actor, action, from, to,
                page ?? 1, pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok, ValidationStatus))
            .RequireAuthorization(PermissionPolicies.For(AuditPermission))
            .WithSummary("List the activity log for global administrators")
            .Produces<AdminAuditPage>().ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/facets", async (ClaimsPrincipal principal, ISender sender, CancellationToken ct)
            => (await sender.Send(new GetAdminAuditFacetsQuery(AccessClaims.UserIdOf(principal)), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(PermissionPolicies.For(AuditPermission))
            .WithSummary("Read activity log filter values")
            .Produces<AdminAuditFacets>();

        group.MapPost("/exports", async (ExportReceipt body, ClaimsPrincipal principal, HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new RecordAdminExportCommand(AccessClaims.UserIdOf(principal), body.List, body.CityId,
                body.Rows, body.Filters, http.Connection.RemoteIpAddress?.ToString()), ct))
                .ToHttpResult(TypedResults.NoContent, ValidationStatus))
            .RequireIdempotencyKey(AuthorizeReceiptAsync)
            .WithSummary("Record a permission-checked spreadsheet export receipt")
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status400BadRequest);

        v1.MapGet("/admin/exports/audit", ServeExportAsync)
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AuditPermission))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-audit")
            .WithSummary("Serve a bounded and audited activity log export")
            .Produces<AdminAuditExport>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        // Each exportable list has its own literal route, which routing prefers over this parameter.
        v1.MapGet("/admin/exports/{list}", async (string list, ClaimsPrincipal principal, ISender sender, CancellationToken ct)
            => (await sender.Send(new GetUnsupportedExportQuery(AccessClaims.UserIdOf(principal), list), ct))
                .ToHttpResult(TypedResults.NoContent))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.ActiveAdmin)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-audit")
            .WithSummary("Answer 404 for a list that has no export")
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async ValueTask<Result<string>> AuthorizeReceiptAsync(EndpointFilterInvocationContext context)
    {
        var http = context.HttpContext;
        var body = context.GetArgument<ExportReceipt>(0);
        var sender = http.RequestServices.GetRequiredService<ISender>();
        return await sender.Send(new GetAdminExportScopeQuery(AccessClaims.UserIdOf(http.User), body.List, body.CityId), http.RequestAborted);
    }

    private static async Task<IResult> ServeExportAsync([FromQuery(Name = "filters[actor]")] string? actor,
        [FromQuery(Name = "filters[action]")] string? action, [FromQuery(Name = "filters[from]")] DateOnly? from,
        [FromQuery(Name = "filters[to]")] DateOnly? to,
        ClaimsPrincipal principal, HttpContext http, ISender sender, CancellationToken ct)
        => (await sender.Send(new ExportAdminAuditCommand(new ListAdminAuditQuery(AccessClaims.UserIdOf(principal), actor,
            action, from, to, 1, 20), http.Connection.RemoteIpAddress?.ToString()), ct)).ToHttpResult(TypedResults.Ok, ValidationStatus);
}
