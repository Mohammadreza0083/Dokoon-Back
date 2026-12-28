using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed partial class RefundProcessor(IServiceScopeFactory scopes, TimeProvider clock, ILogger<RefundProcessor> logger)
    : BackgroundService
{
    public async Task RunOnceAsync(CancellationToken ct)
    {
        Guid[] pending;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
            pending = await db.Refunds.Where(refund => refund.Status == RefundStatus.Pending)
                .OrderBy(refund => refund.CreatedAt).ThenBy(refund => refund.Id)
                .Take(100).Select(refund => refund.Id).ToArrayAsync(ct);
        }

        foreach (var id in pending)
        {
            await ProcessAsync(id, ct);
        }
    }

    private async Task ProcessAsync(Guid id, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<PaymentsDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var refund = await services.GetRequiredService<RefundStore>().LockAsync(id, ct);
        if (refund is not { Status: RefundStatus.Pending })
        {
            return;
        }

        var payment = await db.Payments.AsNoTracking().SingleAsync(value => value.Id == refund.PaymentId, ct);
        var gateway = services.GetRequiredService<IPaymentGatewayRegistry>().Find(payment.Kind);
        var manual = gateway is not { SupportsRefund: true, IsConfigured: true }
            || (refund.AmountToman < payment.AmountToman && !gateway.SupportsPartialRefund)
            || !await TryCompleteAsync(gateway, payment, refund, ct);
        if (manual)
        {
            refund.RequireManual(clock.GetUtcNow());
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (manual)
        {
            services.GetRequiredService<IPaymentAlerts>().Raise("refund_manual", id);
        }
    }

    private async Task<bool> TryCompleteAsync(IPaymentGateway gateway, Payment payment, Refund refund, CancellationToken ct)
    {
        if (payment.ProviderRef is not { } providerRef)
        {
            return false;
        }

        var result = await gateway.RefundAsync(new GatewayRefundRequest(providerRef, payment.RefNumber,
            refund.AmountToman * 10), ct);
        return result.IsSuccess && refund.Complete(result.Value.RefundRef, null, clock.GetUtcNow()).IsSuccess;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30), clock);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogSweepFailed(logger, error.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refund sweep failed ({ErrorType})")]
    private static partial void LogSweepFailed(ILogger logger, string errorType);
}
