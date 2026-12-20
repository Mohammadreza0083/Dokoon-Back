using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Promotions.Domain.Promos;
using Dokoon.Modules.Promotions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class ReservationSweeper(
    PromotionsDbContext db, IOrderPaymentView orders, IOptions<PromotionsOptions> options, TimeProvider clock)
{
    private const int BatchSize = 100;

    public async Task RunOnceAsync(CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow().AddMinutes(-options.Value.ReservationSweepMinutes);
        var last = Guid.Empty;
        var candidates = db.PromoReservations.AsNoTracking().Where(r => r.Status == PromoReservation.Reserved && r.CreatedAt < cutoff);
        while (true)
        {
            var batch = await candidates.Where(r => r.Id.CompareTo(last) > 0).OrderBy(r => r.Id).Take(BatchSize)
                .Select(r => new { r.Id, r.OrderId }).ToArrayAsync(ct);
            if (batch.Length == 0)
            {
                break;
            }

            var ids = batch.Select(r => r.OrderId).ToArray();
            var existing = (await orders.GetAsync(ids, ct)).ToDictionary(order => order.OrderId);
            var delivered = existing.Values.Where(order => order.Status == "DELIVERED").Select(order => order.OrderId).ToArray();
            if (delivered.Length > 0)
            {
                await db.PromoReservations.Where(r => delivered.Contains(r.OrderId) && r.Status == PromoReservation.Reserved)
                    .ExecuteUpdateAsync(row => row.SetProperty(r => r.Status, PromoReservation.Consumed), ct);
            }

            var abandoned = ids.Where(id => !existing.TryGetValue(id, out var order) || IsFailed(order.Status)).ToArray();
            if (abandoned.Length > 0)
            {
                await ReservationReleaseConsumers.ReleaseOrdersAsync(db, abandoned, ct);
            }

            last = batch[^1].Id;
        }
    }

    private static bool IsFailed(string status)
        => status is "REJECTED" or "CANCELED_BY_CUSTOMER" or "CANCELED_BY_RESTAURANT" or "EXPIRED" or "PAYMENT_FAILED";
}

public sealed partial class ReservationSweepWorker(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<ReservationSweepWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15), clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ReservationSweeper>().RunOnceAsync(stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogFailure(error.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Promotion reservation sweep failed ({ErrorType})")]
    private partial void LogFailure(string errorType);
}
