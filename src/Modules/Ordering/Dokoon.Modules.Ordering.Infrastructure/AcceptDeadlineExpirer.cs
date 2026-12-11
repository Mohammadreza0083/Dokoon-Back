// TDD skeleton (E6)
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class AcceptDeadlineExpirer(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<AcceptDeadlineExpirer> logger) : BackgroundService
{
    public Task RunOnceAsync(CancellationToken ct)
    {
        _ = (scopes, clock, logger);
        throw new NotImplementedException();
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => throw new NotImplementedException();
}
