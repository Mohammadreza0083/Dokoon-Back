using System.Net;
using Dokoon.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Dokoon.Api.Tests;

public sealed class HealthTests(DokoonApiFactory f) : IClassFixture<DokoonApiFactory>
{
    [Fact]
    public async Task Liveness_is_healthy_without_dependencies()
    {
        var res = await f.Https().GetAsync("/health/live", TestContext.Current.CancellationToken);
        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await res.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe("Healthy");
    }

    [Fact]
    public void Readiness_checks_database_redis_and_storage()
    {
        var regs = f.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;
        foreach (var name in new[] { "postgres", "redis", "storage" })
            regs.ShouldContain(r => r.Name == name && r.Tags.Contains("ready"));
    }
}
