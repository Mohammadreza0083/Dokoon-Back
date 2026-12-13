using Dokoon.Modules.Payments.Application.Refunds;
using Hangfire;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed partial class PaymentReconciler(IServiceScopeFactory scopeFactory, TimeProvider clock,
    IOptions<PaymentsOptions> options, ILogger<PaymentReconciler> logger, IBackgroundJobClient? jobs = null) : BackgroundService
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.TryFindSystemTimeZoneById("Asia/Tehran", out var tehran)
        ? tehran
        : TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time");

    internal static DateTimeOffset TehranUtc(DateOnly day, TimeOnly time)
        => new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(time), Tehran));

    private static DateOnly TehranDay(DateTimeOffset utc)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, Tehran).DateTime);

    public Task RunOnceAsync(CancellationToken ct) => RunOnceAsync(TehranDay(clock.GetUtcNow()).AddDays(-1), ct);

    public async Task RunOnceAsync(DateOnly day, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ReconcileCommand(day), ct);
        if (result.IsFailure)
        {
            LogFailed(logger, day, result.Error.Code);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var scheduledTime = options.Value.ReconcileAtLocal;
        var scheduledDay = TehranDay(clock.GetUtcNow());

        while (!stoppingToken.IsCancellationRequested)
        {
            var wait = TehranUtc(scheduledDay, scheduledTime) - clock.GetUtcNow();
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, clock, stoppingToken);
            }

            // After a clock jump, reconcile the latest due day rather than replaying missed timer ticks.
            var now = clock.GetUtcNow();
            var today = TehranDay(now);
            var latestDue = TehranUtc(today, scheduledTime) <= now ? today : today.AddDays(-1);
            if (latestDue < scheduledDay)
            {
                continue;
            }

            var day = latestDue.AddDays(-1);
            try
            {
                if (jobs is null)
                {
                    await RunOnceAsync(day, stoppingToken);
                }
                else
                {
                    jobs.Enqueue<PaymentReconciliationJob>(PaymentReconciliationJob.Queue,
                        job => job.RunAsync(day, CancellationToken.None));
                }

                scheduledDay = latestDue.AddDays(1);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogFailed(logger, day, error.GetType().Name);
                await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Payment reconciliation for {Day} failed ({Failure})")]
    private static partial void LogFailed(ILogger logger, DateOnly day, string failure);
}
