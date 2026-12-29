using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Payments.Application.Payments;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Payments.Endpoints;

/// <summary>The browser return of a gateway: anonymous, rate limited, always a redirect.</summary>
internal static class PaymentCallbackEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/payments/callback/{provider}",
                async (string provider, HttpRequest request, ISender sender, CancellationToken ct)
                    => (await sender.Send(new HandleCallbackCommand(provider,
                            request.Query.ToDictionary(pair => pair.Key, pair => pair.Value.ToString(),
                                StringComparer.Ordinal)), ct))
                        .ToHttpResult(uri => Results.Redirect(uri.OriginalString)))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Public)
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithTags("payments")
            .WithSummary("Return from the payment gateway")
            .WithDescription("The query string is never trusted: the payment is verified server-side and the response " +
                             "redirects to the app with the order id and the result.");
    }
}
