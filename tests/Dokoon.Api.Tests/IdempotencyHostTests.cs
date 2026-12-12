using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Application.Idempotency;
using Dokoon.BuildingBlocks.Infrastructure.Idempotency;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.Tests;

public sealed class IdempotencyHostTests
{
    [Fact]
    public void The_host_resolves_the_platform_store_in_each_request_scope()
    {
        using var api = new DokoonApiFactory();
        using var first = api.Services.CreateScope();
        using var second = api.Services.CreateScope();

        var store = first.ServiceProvider.GetRequiredService<IIdempotencyStore>().ShouldBeOfType<IdempotencyStore>();
        first.ServiceProvider.GetRequiredService<IIdempotencyStore>().ShouldBeSameAs(store);
        second.ServiceProvider.GetRequiredService<IIdempotencyStore>().ShouldNotBeSameAs(store);
    }
}
