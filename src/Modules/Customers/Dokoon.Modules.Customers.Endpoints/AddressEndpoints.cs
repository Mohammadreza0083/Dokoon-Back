using System.Security.Claims;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Customers.Application.Addresses;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Customers.Endpoints;

/// <summary>B-20. Thin: bind, send one message, map the result. Every route needs a customer session.</summary>
internal static class AddressEndpoints
{
    private const string Tag = "profile";

    public static void Map(IEndpointRouteBuilder v1)
    {
        var g = v1.MapGroup("/addresses")
            .RequireAuthorization(AuthorizationPolicies.Customer)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags(Tag);

        g.MapGet("", async (string? cursor, int? limit, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListAddressesQuery(AccessClaims.UserIdOf(user), new PageRequest(cursor, limit ?? 20)), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("The customer's addresses, newest first")
            .WithDescription("Keyset paged: pass nextCursor back as cursor. limit 1..50, default 20. inZone is computed when read.")
            .Produces<CursorPage<AddressDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        g.MapPost("", async (AddressInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new CreateAddressCommand(AccessClaims.UserIdOf(user), body), ct))
                    .ToHttpResult(a => TypedResults.Created($"/v1/addresses/{a.Id}", a)))
            .WithSummary("Save an address")
            .Produces<AddressDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        g.MapPatch("/{id:guid}", async (Guid id, AddressInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new UpdateAddressCommand(AccessClaims.UserIdOf(user), id, body), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Change an address")
            .Produces<AddressDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        g.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new DeleteAddressCommand(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(() => TypedResults.NoContent()))
            .WithSummary("Delete an address")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
