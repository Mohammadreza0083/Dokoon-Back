using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed partial class NotificationRetentionJob(IServiceScopeFactory scopes, TimeProvider clock,
    IOptions<NotificationsOptions> options, ILogger<NotificationRetentionJob> logger) : BackgroundService
{
    private const int BatchSize = 1000;

    public async Task RunOnceAsync(CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow().AddDays(-options.Value.RetentionDays);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
        var expired = db.Notifications.Where(row => row.CreatedAt < cutoff);

        int deleted;
        do
        {
            var batch = expired.OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).Take(BatchSize).Select(row => row.Id);
            deleted = await expired.Where(row => batch.Contains(row.Id)).ExecuteDeleteAsync(ct);
        }
        while (deleted == BatchSize);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1), clock);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Notification retention sweep failed ({ErrorType})")]
    private partial void LogFailed(string errorType);
}
