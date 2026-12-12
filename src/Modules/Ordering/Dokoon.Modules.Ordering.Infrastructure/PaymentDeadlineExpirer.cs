// TDD skeleton (E8)
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class PaymentDeadlineExpirer : BackgroundService
{
    public Task RunOnceAsync(CancellationToken ct) => throw new NotImplementedException();

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => throw new NotImplementedException();
}
