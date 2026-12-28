using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Media.Application.UploadImage;
using Dokoon.Modules.Media.Domain;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Media.Endpoints;

/// <summary>B-18. Thin: bind the file, send one command, map the result.</summary>
internal static class MediaEndpoints
{
    // The file limit plus room for the multipart envelope; larger bodies are cut off by Kestrel (413).
    private const long BodyLimit = MediaPolicy.MaxBytes + (64 * 1024);

    public static void Map(IEndpointRouteBuilder v1)
        => v1.MapPost("/uploads", async (IFormFile file, [FromForm] string? purpose, ClaimsPrincipal user, ISender sender, CancellationToken ct) =>
            {
                await using var content = file.OpenReadStream();
                return (await sender.Send(new UploadImageCommand(AccessClaims.UserIdOf(user), content, file.Length, purpose), ct))
                    .ToHttpResult(r => TypedResults.Created((string?)null, r));
            })
            // Bearer clients only: the CSRF filter refuses multipart bodies on cookie sessions, so no antiforgery token
            // is needed here (and the framework's form antiforgery is not used in this API).
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(BodyLimit))
            .RequireRateLimiting(RateLimitPolicies.Upload)
            .WithTags("content")
            .WithSummary("Upload an image")
            .WithDescription(
                "multipart/form-data with one field \"file\": JPEG, PNG or WebP up to 5 MB, recognized by its bytes, not its "
                + "name. The server re-encodes it (EXIF and GPS removed, longest edge at most 2048 px) and answers its id and "
                + "a signed URL valid for 10 minutes.")
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<UploadedImage>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
}
