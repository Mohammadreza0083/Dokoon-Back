using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Onboarding.Application.Couriers;
using Dokoon.Modules.Onboarding.Application.Fleets;
using Dokoon.Modules.Onboarding.Application.Registration;
using Dokoon.Modules.Onboarding.Application.ShebaChange;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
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

        r.MapPost("/me/sheba-change/otp", async (ClaimsPrincipal user, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(new RequestShebaChangeOtpCommand(
                        AccessClaims.UserIdOf(user), PartnerSurface.Restaurant, http.Connection.RemoteIpAddress?.ToString(), null), ct))
                    .ToHttpResult(TypedResults.Ok))
            .RequireRateLimiting(RateLimitPolicies.Otp)
            .WithSummary("Send a Sheba-change code to the manager's own phone")
            .WithDescription(
                "No body: the code goes to the phone of the signed-in manager, never to a number from the client. "
                + "Only an active registration may ask (409 NOT_REGISTERED). The code is valid 2 minutes and is "
                + "separate from the sign-in code.")
            .Produces<StepUpChallengeDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        r.MapPost("/me/sheba-change", async (ShebaChangeInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new RequestShebaChangeCommand(AccessClaims.UserIdOf(user), PartnerSurface.Restaurant, body), ct))
                    .ToHttpResult(() => TypedResults.Accepted((string?)null)))
            .RequireRateLimiting(RateLimitPolicies.Otp)
            .WithSummary("Request a Sheba change")
            .WithDescription(
                "Validates the Sheba first, refuses a second pending request (409) or the current account (422), then "
                + "confirms the step-up code and stores the request for admin review. A wrong or expired code is 422, "
                + "a locked one 429.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        var c = v1.MapGroup("/c").RequireAuthorization(AuthorizationPolicies.Courier).WithTags("courier");

        c.MapPost("/registration", async (CourierRegistrationInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new RegisterCourierCommand(AccessClaims.UserIdOf(user), body), ct))
                    .ToHttpResult(() => TypedResults.Created((string?)null)))
            .RequireRateLimiting(RateLimitPolicies.Registration)
            .WithMetadata(new NativeClientCsrfAttribute())
            .WithSummary("Register as an independent courier")
            .WithDescription(
                "Needs a courier session; the user comes from it. A rejected courier may send a new registration "
                + "(the same row is reused); a pending, approved or fleet driver answers 409. vehicleType is "
                + "optional (motorcycle by default).")
            .Produces(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        c.MapPost("/documents/{type}", async (Guid type, IFormFile file, ClaimsPrincipal user, ISender sender, CancellationToken ct) =>
            {
                await using var content = file.OpenReadStream();
                return (await sender.Send(new UploadCourierDocumentCommand(AccessClaims.UserIdOf(user), type, content, file.Length), ct))
                    .ToHttpResult(_ => TypedResults.Accepted((string?)null));
            })
            .DisableAntiforgery()
            .WithMetadata(new NativeClientCsrfAttribute())
            .WithMetadata(new RequestSizeLimitAttribute(IPrivateImageIngest.MaxBytes + (64 * 1024)))
            .RequireRateLimiting(RateLimitPolicies.Upload)
            .WithSummary("Upload one courier document")
            .WithDescription(
                "multipart/form-data with one field \"file\": a JPEG, PNG or WebP image up to 5 MB. type is a document "
                + "type id from /c/doc-types. Independent couriers only: a fleet driver answers 403, and an unregistered "
                + "user 409.")
            .Accepts<IFormFile>("multipart/form-data")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        c.MapGet("/me", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetCourierMeQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("The courier profile")
            .WithDescription(
                "new before registration (docs empty), then the status and one document row per active type: ok "
                + "(approved), wait (waiting) or bad (rejected or not sent). expiresAt is only a warning; an expired "
                + "document is still ok. Fleet drivers have no documents.")
            .Produces<CourierMeDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        c.MapGet("/doc-types", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetCourierDocTypesQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Documents a courier uploads")
            .WithDescription(
                "Managed from the admin panel. Active types only, in display order. A fleet driver gets an empty "
                + "list: the fleet is responsible for its drivers' documents.")
            .ExemptFromPaging("Admin-curated courier document checklist.")
            .Produces<IReadOnlyList<CourierDocTypeDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        c.MapPost("/sheba-change/otp", async (ClaimsPrincipal user, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(new RequestShebaChangeOtpCommand(
                        AccessClaims.UserIdOf(user), PartnerSurface.Courier, http.Connection.RemoteIpAddress?.ToString(), null), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithMetadata(new NativeClientCsrfAttribute())
            .RequireRateLimiting(RateLimitPolicies.Otp)
            .WithSummary("Send a Sheba-change code to the courier's own phone")
            .WithDescription(
                "No body: the code goes to the phone of the signed-in courier. Only an approved independent courier "
                + "may ask; a fleet driver has no account of his own (403 FLEET_DRIVER_NO_SHEBA), others get 409 "
                + "NOT_REGISTERED.")
            .Produces<StepUpChallengeDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        c.MapPost("/sheba-change", async (ShebaChangeInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new RequestShebaChangeCommand(AccessClaims.UserIdOf(user), PartnerSurface.Courier, body), ct))
                    .ToHttpResult(() => TypedResults.Accepted((string?)null)))
            .WithMetadata(new NativeClientCsrfAttribute())
            .RequireRateLimiting(RateLimitPolicies.Otp)
            .WithSummary("Request a Sheba change")
            .WithDescription(
                "Body {sheba, otpCode}. Validates the Sheba first, refuses a second pending request (409) or the "
                + "current account (422), then confirms the step-up code and stores the request for admin review.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        var f = v1.MapGroup("/f").RequireAuthorization(AuthorizationPolicies.FleetManager).WithTags("fleet");

        f.MapGet("/me", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetFleetQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("The manager's fleet profile")
            .WithDescription("Fleet details and how many drivers it has in total and active. Reads work while the fleet is suspended.")
            .Produces<FleetDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        f.MapGet("/drivers", async (string? cursor, int? limit, bool? active, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListFleetDriversQuery(AccessClaims.UserIdOf(user), cursor, limit ?? 20, active), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("List the fleet's drivers")
            .WithDescription("Newest first, cursor-paged; active filters by the driver's active flag.")
            .Produces<Dokoon.BuildingBlocks.Application.Paging.CursorPage<FleetDriverDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        f.MapPost("/drivers", async (AddFleetDriverInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new AddFleetDriverCommand(AccessClaims.UserIdOf(user), body), ct))
                    .ToHttpResult(driver => TypedResults.Created((string?)null, driver)))
            .RequireRateLimiting(RateLimitPolicies.FleetWrite)
            .WithSummary("Add a driver to the fleet")
            .WithDescription(
                "The phone is normalized (Persian digits too) and a missing user is created. A number that is an "
                + "independent courier, already in this fleet or in another fleet answers 409. A suspended fleet "
                + "cannot add drivers.")
            .Produces<FleetDriverDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        f.MapPatch("/drivers/{id:guid}", async (Guid id, UpdateFleetDriverInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new UpdateFleetDriverCommand(AccessClaims.UserIdOf(user), id, body), ct))
                    .ToHttpResult(TypedResults.Ok))
            .RequireRateLimiting(RateLimitPolicies.FleetWrite)
            .WithSummary("Activate, deactivate or rename a driver")
            .WithDescription(
                "Only a driver of this fleet (another fleet's driver is 404). Deactivation revokes the driver's courier "
                + "sessions; the customer session of the same person stays. An empty body is 422.")
            .Produces<FleetDriverDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
