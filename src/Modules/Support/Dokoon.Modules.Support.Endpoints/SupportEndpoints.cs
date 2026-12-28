using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Support.Application;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Support.Endpoints;

internal static class SupportEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var api = v1.MapGroup("").WithTags("support").RequireRateLimiting(RateLimitPolicies.General);
        api.MapPost("/partner-requests", async (ApplyCommand body, ISender sender, CancellationToken ct)
                => (await sender.Send(body, ct)).ToHttpResult(() => TypedResults.StatusCode(StatusCodes.Status201Created)))
            .AllowAnonymous().WithSummary("Apply as a partner").Produces(201).ProducesProblem(429);
        api.MapPut("/c/consent", async (ConsentBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ConsentCommand(AccessClaims.UserIdOf(user), body.Performance, body.Analytics), ct)).ToHttpResult(TypedResults.NoContent))
            .RequireAuthorization(AuthorizationPolicies.Courier)
            .WithMetadata(new NativeClientCsrfAttribute())
            .WithSummary("Save courier cookie choices").Produces(204);
        MapTickets(api.MapGroup("/support").RequireAuthorization(AuthorizationPolicies.Customer), "CUSTOMER");
        var restaurant = api.MapGroup("/r/support").RequireAuthorization(AuthorizationPolicies.Restaurant);
        var courier = api.MapGroup("/c/support").RequireAuthorization(AuthorizationPolicies.Courier)
            .WithMetadata(new NativeClientCsrfAttribute());
        MapSettings(restaurant, true);
        MapSettings(courier, false);
        MapFaq(api, "/r/faq", "RESTAURANT", AuthorizationPolicies.Restaurant);
        MapFaq(api, "/c/faq", "COURIER", AuthorizationPolicies.Courier);
        MapTickets(restaurant, "RESTAURANT");
        MapTickets(courier, "COURIER");
    }

    private static void MapSettings(RouteGroupBuilder group, bool restaurant)
        => group.MapGet("/settings", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new SettingsQuery(restaurant), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Get support settings").Produces<SettingsDto>();

    private static void MapFaq(RouteGroupBuilder api, string path, string role, string policy)
        => api.MapGet(path, async (ISender sender, CancellationToken ct)
                => (await sender.Send(new FaqQuery(role), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(policy)
            .WithSummary("List frequent questions").Produces<Faq[]>()
            .ExemptFromPaging("Admin-written list of at most 100 questions.");

    private static void MapTickets(RouteGroupBuilder group, string role)
    {
        group.MapGet("/reasons", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new ReasonsQuery(role), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("List ticket reasons").Produces<ReasonDto[]>()
            .ExemptFromPaging("The role-specific ticket reason picker returns the complete bounded list.");
        group.MapGet("/tickets", async (string? cursor, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListTicketsQuery(new(AccessClaims.UserIdOf(user), role), cursor), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("List owned tickets").Produces<TicketPage>();
        group.MapGet("/tickets/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetTicketQuery(new(AccessClaims.UserIdOf(user), role), id), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Read an owned ticket").Produces<TicketDto>().ProducesProblem(404);
        group.MapPost("/tickets", async (CreateBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new CreateTicketCommand(new(AccessClaims.UserIdOf(user), role), body.ReasonCode, body.Text, body.OrderId, body.AttachmentIds), ct))
                    .ToHttpResult(dto => TypedResults.Json(dto, statusCode: 201)))
            .RequireIdempotencyKey().WithSummary("Create a support ticket").Produces<TicketDto>(201).ProducesProblem(404);
        group.MapPost("/tickets/{id:guid}/messages", async (Guid id, MessageBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SendMessageCommand(new(AccessClaims.UserIdOf(user), role), id, body.Text, body.AttachmentIds), ct))
                    .ToHttpResult(dto => TypedResults.Json(dto, statusCode: 201)))
            .RequireIdempotencyKey().WithSummary("Add a ticket message").Produces<TicketDto>(201).ProducesProblem(404);
    }

    private sealed record CreateBody(string ReasonCode, string Text, Guid? OrderId, Guid[]? AttachmentIds);
    private sealed record MessageBody(string Text, Guid[]? AttachmentIds);
    private sealed record ConsentBody(bool Performance, bool Analytics);
}
