using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Support.Application;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Support.Endpoints;

internal static class AdminInboxEndpoints
{
    private static readonly IReadOnlyDictionary<string, int> AdminValidationStatus = new Dictionary<string, int>
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
        ["ATTACHMENT_INVALID"] = StatusCodes.Status400BadRequest,
    };

    public static void Map(IEndpointRouteBuilder v1)
    {
        var settings = v1.MapGroup("/admin/support")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(InboxQuery.Manage))
            .RequireRateLimiting(RateLimitPolicies.General).WithTags("support");
        settings.MapGet("/settings", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new AdminSettingsQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok));
        settings.MapGet("/reasons", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new AdminSettingsQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(dto => TypedResults.Ok(new { dto.Reasons })));
        settings.MapPut("/settings", async (SettingsBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SaveSettingsCommand(AccessClaims.UserIdOf(user),
                    new(body.Phone, body.RestaurantPriorityPhone, body.WorkingHours, body.ActiveOrderGraceMinutes,
                        body.Attachments, body.Reasons, body.RestaurantFaq, body.RejectReasons, body.CourierFaq), body.Reason, body.Password), ct))
                    .ToHttpResult(TypedResults.Ok, AdminValidationStatus))
            .RequireIdempotencyKey();
        var group = v1.MapGroup("/admin/support/tickets")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(InboxQuery.Manage))
            .RequireRateLimiting(RateLimitPolicies.General).WithTags("support");
        group.MapGet("", async (Guid? cityId, string? role, string? status, string? reasonCode, string? q, bool? archived,
                int? page, int? pageSize, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new InboxQuery(AccessClaims.UserIdOf(user), cityId, role, status, reasonCode, q,
                archived ?? false, page ?? 1, pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok));
        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ThreadCommand(AccessClaims.UserIdOf(user), id, TicketAction.Open), ct)).ToHttpResult(TypedResults.Ok));
        group.MapPost("/{id:guid}/messages", async (Guid id, Reply body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ThreadCommand(AccessClaims.UserIdOf(user), id, TicketAction.Reply, body.Text, AttachmentIds: body.AttachmentIds), ct))
                    .ToHttpResult(dto => TypedResults.Json(dto, statusCode: 201), AdminValidationStatus))
            .RequireIdempotencyKey();
        group.MapPost("/{id:guid}/notes", async (Guid id, Note body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ThreadCommand(AccessClaims.UserIdOf(user), id, TicketAction.Note, body.Text), ct))
                .ToHttpResult(_ => TypedResults.StatusCode(201)));
        group.MapPost("/{id:guid}/archive", async (Guid id, Archive body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ThreadCommand(AccessClaims.UserIdOf(user), id, TicketAction.Archive, Archived: body.Archived), ct))
                .ToHttpResult(_ => TypedResults.NoContent()));
    }

    private sealed record SettingsBody(string? Phone, string? RestaurantPriorityPhone, Hours? WorkingHours,
        int ActiveOrderGraceMinutes, FileRules Attachments, Dictionary<string, ReasonDto[]> Reasons,
        Faq[]? RestaurantFaq, Rejection[]? RejectReasons, string Reason, string Password, Faq[]? CourierFaq = null);
    private sealed record Reply(string Text, Guid[]? AttachmentIds);
    private sealed record Note(string Text);
    private sealed record Archive(bool? Archived);
}
