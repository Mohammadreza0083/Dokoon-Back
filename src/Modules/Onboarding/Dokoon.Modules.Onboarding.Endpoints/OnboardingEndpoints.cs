using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Onboarding.Application.Registration;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Onboarding.Endpoints;

/// <summary>B-28. Thin: bind, send one command or query, map the result.</summary>
internal static class OnboardingEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var r = v1.MapGroup("/r").RequireAuthorization(AuthorizationPolicies.Restaurant).WithTags("settings");

        r.MapPost("/registration", async (RestaurantRegistrationInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SubmitRestaurantRegistrationCommand(AccessClaims.UserIdOf(user), body), ct))
                    .ToHttpResult(result => TypedResults.Created((string?)null, result)))
            .RequireRateLimiting(RateLimitPolicies.Registration)
            .WithSummary("Submit a new restaurant registration")
            .WithDescription(
                "Needs a verified restaurant session; the manager comes from it, never from the body. The point must be "
                + "inside a service zone and every document id must be an upload of the same user. A rejected "
                + "registration can be submitted again; a pending or active one answers 409.")
            .Produces<RegistrationAcceptedDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        r.MapGet("/registration/status", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetRestaurantRegistrationStatusQuery(AccessClaims.UserIdOf(user)), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("Approval status of this restaurant")
            .WithDescription(
                "new when nothing was submitted yet, then pending, needs_docs (a required registration document is "
                + "missing or rejected), rejected (with reason) or active. missingDocTypeIds lists the required "
                + "registration document types still missing.")
            .Produces<RegistrationStatusDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        r.MapPost("/docs", async (AttachRestaurantDocumentInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new AttachRestaurantDocumentCommand(AccessClaims.UserIdOf(user), body.DocTypeId, body.UploadId), ct))
                    .ToHttpResult(() => TypedResults.Created((string?)null)))
            .WithSummary("Attach an uploaded file to a document type")
            .WithDescription(
                "The registration must exist; the document type must be active for restaurants and the upload must "
                + "belong to the same user. Sending a new file for the same type replaces the old one.")
            .Produces(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        r.MapGet("/doc-types", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetRestaurantDocTypesQuery(AccessClaims.UserIdOf(user)), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("Documents a restaurant uploads")
            .WithDescription(
                "Managed from the admin panel. Active types only, in display order, with their stage "
                + "(registration or later) and whether this user already uploaded one.")
            .ExemptFromPaging("Admin-curated restaurant document checklist.")
            .Produces<IReadOnlyList<RestaurantDocTypeDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
