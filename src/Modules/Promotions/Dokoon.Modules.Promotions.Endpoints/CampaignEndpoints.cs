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
        var campaigns = v1.MapGroup("/campaigns").WithTags("discovery")
            .AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Public);

        campaigns.MapGet("", async (Guid? cityId, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListCampaignsQuery(cityId), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("List active campaigns in priority order")
            .WithDescription("Supply a cityId to include nationwide campaigns and campaigns in that city.")
            .ExemptFromPaging("Returns active campaigns only, as a contract-defined array.")
            .Produces<IReadOnlyList<CampaignDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        campaigns.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetCampaignQuery(id), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Read an active campaign")
            .WithDescription("The id is the campaign's UUID from the campaign list or a home banner.")
            .Produces<CampaignDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
