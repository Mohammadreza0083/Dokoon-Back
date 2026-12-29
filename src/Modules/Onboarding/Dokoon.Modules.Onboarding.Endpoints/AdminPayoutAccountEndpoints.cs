using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Onboarding.Application.Admin;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Onboarding.Endpoints;

internal static class AdminPayoutAccountEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var accounts = v1.MapGroup("/admin/payout-accounts/{kind}/{id:guid}")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(RegistrationAdminPolicy.Review))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-partners")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        accounts.MapGet("", async (string kind, Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new GetPayoutAccountQuery(AccessClaims.UserIdOf(user), kind, id), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Read a partner's masked payout account and its check (super admin)")
            .Produces<PayoutAccountDto>();

        accounts.MapPost("/reveal", async (string kind, Guid id, ClaimsPrincipal user, ISender sender, HttpResponse response, CancellationToken ct)
            =>
            {
                response.Headers.CacheControl = "no-store";
                return (await sender.Send(new RevealPayoutShebaCommand(AccessClaims.UserIdOf(user), kind, id), ct)).ToHttpResult(TypedResults.Ok);
            })
            .WithSummary("Show the full account on file for the bank check (super admin, audited)")
            .Produces<PayoutShebaDto>()
            .ProducesProblem(StatusCodes.Status409Conflict);

        accounts.MapPut("", async (string kind, Guid id, VerifyPayoutAccountInput input, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new VerifyPayoutAccountCommand(AccessClaims.UserIdOf(user), kind, id, input), ct)).ToHttpResult(TypedResults.Ok))
            .RequireIdempotencyKey()
            .WithSummary("Record the holder an admin checked with the bank (super admin, confirmed with the password)")
            .Produces<PayoutAccountDto>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);
    }
}
