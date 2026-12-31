using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Content.Application;
using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Domain;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Content.Endpoints;

/// <summary>B-17. Thin: bind, send one query, map the result.</summary>
internal static class ContentEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        MapPublic(v1);
        MapRestaurant(v1.MapGroup("/r").RequireAuthorization(AuthorizationPolicies.Restaurant).WithTags("settings"));
    }

    private static void MapPublic(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/app/config", async (System.Security.Claims.ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetAppConfigQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .Public("Boot configuration of the app",
                "Minimum app version, maintenance flag, enabled map providers (Neshan, Balad) with the default one, and feature flags.")
            .Produces<AppConfigView>();

        v1.MapGet("/content/{key}", async (string key, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetContentPageQuery(key), ct)).ToHttpResult(TypedResults.Ok))
            .Public("A published content page",
                "key is about, terms, privacy, cookies or partner-terms (exact, lower case). Unpublished partner terms return an empty body.")
            .Produces<PageView>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("/r/terms", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new GetContentPageQuery("partner-terms"), ct)).ToHttpResult(TypedResults.Ok))
            .Public("Restaurant partner terms", "The current public terms and their version for registration.")
            .Produces<PageView>();

        v1.MapGet("/support/info", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new GetSupportInfoQuery(), ct)).ToHttpResult(r => TypedResults.Ok(SupportInfoResponse.From(r))))
            .Public("Support contacts, FAQs and social links", "Everything the support screen shows, in the admin's order.")
            .Produces<SupportInfoResponse>();
    }

    private static void MapRestaurant(RouteGroupBuilder r)
    {
        r.MapGet("/reject-reasons", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new GetRejectReasonsQuery(), ct))
                    .ToHttpResult(list => TypedResults.Ok(list.Select(x => new RejectReasonResponse(x.Id, x.Label, x.Fault, x.AppliesTo)).ToList())))
            .WithTags("orders")
            .Partner("Reasons to reject an order", "Managed from the admin panel. Active reasons only, in display order.")
            .ExemptFromPaging("Admin-curated order rejection menu.")
            .Produces<IReadOnlyList<RejectReasonResponse>>();
    }

    private static RouteHandlerBuilder Public(this RouteHandlerBuilder b, string summary, string description)
        => b.AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Public)
            .WithTags("content")
            .WithSummary(summary)
            .WithDescription(description)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private static RouteHandlerBuilder Partner(this RouteHandlerBuilder b, string summary, string description)
        => b.WithSummary(summary)
            .WithDescription(description + " Needs a session of this app; another app's session answers 403.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
}
