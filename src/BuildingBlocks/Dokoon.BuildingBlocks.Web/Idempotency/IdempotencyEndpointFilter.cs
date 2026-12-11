// TDD skeleton (E6)
using Dokoon.BuildingBlocks.Application.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.BuildingBlocks.Web.Idempotency;

public sealed class IdempotencyEndpointFilter(IIdempotencyStore store, bool required) : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        _ = store;
        _ = required;
        throw new NotImplementedException();
    }
}

public static class IdempotencyEndpointExtensions
{
    public static RouteHandlerBuilder RequireIdempotencyKey(this RouteHandlerBuilder endpoint)
        => AddFilter(endpoint, required: true);

    public static RouteHandlerBuilder AcceptIdempotencyKey(this RouteHandlerBuilder endpoint)
        => AddFilter(endpoint, required: false);

    private static RouteHandlerBuilder AddFilter(RouteHandlerBuilder endpoint, bool required)
        => endpoint.AddEndpointFilterFactory((_, next) => invocation =>
        {
            var store = invocation.HttpContext.RequestServices.GetRequiredService<IIdempotencyStore>();
            return new IdempotencyEndpointFilter(store, required).InvokeAsync(invocation, next);
        });
}
