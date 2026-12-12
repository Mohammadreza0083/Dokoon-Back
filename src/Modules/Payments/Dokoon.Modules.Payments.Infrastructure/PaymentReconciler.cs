// TDD skeleton (E8)
using Dokoon.Modules.Payments.Application.Refunds;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed class PaymentReconciler(IServiceScopeFactory scopeFactory) : BackgroundService
{
    public Task RunOnceAsync(CancellationToken ct) => throw new NotImplementedException();

    public async Task RunOnceAsync(DateOnly day, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ReconcileCommand(day), ct);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => throw new NotImplementedException();
}
