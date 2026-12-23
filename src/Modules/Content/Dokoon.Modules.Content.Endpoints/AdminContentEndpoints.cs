using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Application.Admin;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Content.Endpoints;

internal static class AdminContentEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var admin = v1.MapGroup("/admin")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(ContentAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-content")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        admin.MapGet("/app/config", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ReadAdminAppConfigQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminAppConfig>();

        admin.MapPut("/app/config", async (AdminAppConfig body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ReplaceAdminAppConfigCommand(AccessClaims.UserIdOf(user), body), ct)).ToHttpResult(TypedResults.Ok))
            .AcceptIdempotencyKey()
            .Produces<AdminAppConfig>();

        admin.MapGet("/content/pages/{slug}", async (string slug, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ReadAdminContentPageQuery(AccessClaims.UserIdOf(user), slug), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminContentPage>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPut("/content/pages/partner-terms", async (PublishPartnerTermsInput body, ClaimsPrincipal user, ISender sender,
                CancellationToken ct)
            => (await sender.Send(new PublishPartnerTermsCommand(AccessClaims.UserIdOf(user), body), ct)).ToHttpResult(TypedResults.Ok))
            .RequireIdempotencyKey()
            .Produces<PageView>().ProducesProblem(400).ProducesProblem(409).ProducesProblem(422).ProducesProblem(423);

        admin.MapPut("/content/pages/{slug}", async (string slug, AdminContentPage body, ClaimsPrincipal user, ISender sender,
                CancellationToken ct)
            => (await sender.Send(new ReplaceAdminContentPageCommand(AccessClaims.UserIdOf(user), slug, body), ct))
                .ToHttpResult(TypedResults.Ok))
            .Produces<AdminContentPage>();

        admin.MapGet("/content/faqs", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ReadAdminFaqsQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminFaqList>();

        admin.MapPut("/content/faqs", async (AdminFaqList body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ReplaceAdminFaqsCommand(AccessClaims.UserIdOf(user), body), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminFaqList>();
    }
}
