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
        MapCourier(v1.MapGroup("/c").RequireAuthorization(AuthorizationPolicies.Courier).WithTags("courier"));
    }

    private static void MapPublic(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/app/config", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new GetAppConfigQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .Public("Boot configuration of the app",
                "Minimum app version, maintenance flag, enabled map providers (Neshan, Balad) with the default one, and feature flags.")
            .Produces<AppConfigView>();

        v1.MapGet("/content/{key}", async (string key, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetContentPageQuery(key), ct)).ToHttpResult(TypedResults.Ok))
            .Public("A published content page",
                "key is about, terms or privacy (exact, lower case). Another key answers 422; a page not yet published answers 404.")
            .Produces<PageView>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("/support/info", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new GetSupportInfoQuery(), ct)).ToHttpResult(r => TypedResults.Ok(SupportInfoResponse.From(r))))
            .Public("Support contacts, FAQs and social links", "Everything the support screen shows, in the admin's order.")
            .Produces<SupportInfoResponse>();
    }

    private static void MapRestaurant(RouteGroupBuilder r)
    {
        r.MapGet("/doc-types", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new GetDocTypesQuery(PartnerAudience.Restaurant), ct))
                    .ToHttpResult(list => TypedResults.Ok(list.Select(RestaurantDocTypeResponse.From).ToList())))
            .Partner("Documents a restaurant uploads", "Managed from the admin panel. Active types only, in display order.")
            .ExemptFromPaging("Admin-curated restaurant document checklist.")
            .Produces<IReadOnlyList<RestaurantDocTypeResponse>>();

        r.MapGet("/reject-reasons", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new GetRejectReasonsQuery(), ct))
                    .ToHttpResult(list => TypedResults.Ok(list.Select(x => new RejectReasonResponse(x.Id.ToString(), x.Label)).ToList())))
            .WithTags("orders")
            .Partner("Reasons to reject an order", "Managed from the admin panel. Active reasons only, in display order.")
            .ExemptFromPaging("Admin-curated order rejection menu.")
            .Produces<IReadOnlyList<RejectReasonResponse>>();
    }

    private static void MapCourier(RouteGroupBuilder c)
        => c.MapGet("/doc-types", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new GetDocTypesQuery(PartnerAudience.Courier), ct))
                    .ToHttpResult(list => TypedResults.Ok(list.Select(CourierDocTypeResponse.From).ToList())))
            .Partner("Documents a courier uploads", "Managed from the admin panel. Active types only, in display order.")
            .ExemptFromPaging("Admin-curated courier document checklist.")
            .Produces<IReadOnlyList<CourierDocTypeResponse>>();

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
