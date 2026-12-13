using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>
/// Expires PENDING_PAYMENT orders whose payment deadline passed, one order per save so a lost
/// race with a late payment only skips that order: the xmin conflict is logged and retried next round.
/// </summary>
public sealed partial class PaymentDeadlineExpirer(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<PaymentDeadlineExpirer> logger) : BackgroundService
{
    public const int BatchSize = 100;
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    public async Task RunOnceAsync(CancellationToken ct)
    {
        Guid[] due;
        var now = clock.GetUtcNow();
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            due = await db.Orders.AsNoTracking()
                .Where(order => order.Status == OrderStatus.PendingPayment && order.PaymentDeadline <= now)
                .OrderBy(order => order.PaymentDeadline)
                .Take(BatchSize)
                .Select(order => order.Id)
                .ToArrayAsync(ct);
        }

        foreach (var id in due)
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            var order = await db.Orders.SingleOrDefaultAsync(value => value.Id == id, ct);
            if (order is not { Status: OrderStatus.PendingPayment } || order.PaymentDeadline > now
                || order.ExpirePayment(now).IsFailure)
            {
                continue;
            }

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                // A payment landed in the same moment; the next round sees the new state.
                LogLostRace(order.Id);
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogFailed(error.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderId} was paid while expiring; skipped")]
    private partial void LogLostRace(Guid orderId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Payment deadline sweep failed ({ErrorType})")]
    private partial void LogFailed(string errorType);
}
