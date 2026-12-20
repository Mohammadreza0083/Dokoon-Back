using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Promotions.Application.Campaigns;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Promotions.Endpoints;

internal static class CampaignEndpoints
{
    internal static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/campaigns", async (Guid? cityId, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListCampaignsQuery(cityId), ct)).ToHttpResult(TypedResults.Ok))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Public)
            .WithTags("discovery")
            .WithSummary("List active campaigns in priority order")
            .WithDescription("Supply a cityId to include nationwide campaigns and campaigns in that city.")
            .ExemptFromPaging($"Contract array limited to {PageRequestValidator.MaxLimit} active campaigns.")
            .Produces<IReadOnlyList<CampaignDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        v1.MapGet("/campaigns/{id:guid}", async (Guid id, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetCampaignQuery(id), ct)).ToHttpResult(TypedResults.Ok))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Public)
            .WithTags("discovery")
            .WithSummary("Read an active campaign")
            .WithDescription("The id is the campaign's UUID from the campaign list or a home banner.")
            .Produces<CampaignDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
