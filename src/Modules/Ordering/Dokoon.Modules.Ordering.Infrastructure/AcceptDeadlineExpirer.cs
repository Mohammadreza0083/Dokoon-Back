using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>
/// Expires PLACED orders whose accept deadline passed, one order per save so a lost race with an
/// accept only skips that order: the xmin conflict is logged and retried on the next round.
/// </summary>
public sealed partial class AcceptDeadlineExpirer(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<AcceptDeadlineExpirer> logger) : BackgroundService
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
                .Where(order => order.Status == OrderStatus.Placed && order.AcceptDeadline <= now)
                .OrderBy(order => order.AcceptDeadline)
                .Take(BatchSize)
                .Select(order => order.Id)
                .ToArrayAsync(ct);
        }

        foreach (var id in due)
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            var order = await db.Orders.SingleOrDefaultAsync(value => value.Id == id, ct);
            if (order is not { Status: OrderStatus.Placed } || order.AcceptDeadline > now || order.Expire(now).IsFailure)
            {
                continue;
            }

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                // The restaurant accepted in the same moment; the next round sees the new state.
                LogLostRace(order.Id, order.RestaurantId);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderId} of restaurant {RestaurantId} was accepted while expiring; skipped")]
    private partial void LogLostRace(Guid orderId, Guid restaurantId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Accept deadline sweep failed ({ErrorType})")]
    private partial void LogFailed(string errorType);
}
