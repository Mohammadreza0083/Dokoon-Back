using Amazon.Runtime;
using Dokoon.Modules.Media.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Media.Infrastructure;

/// <summary>
/// Creates the bucket at start-up (deploy), retrying a few times while storage comes up; failing to reach
/// storage is logged, not fatal (uploads then fail with 503 until it is back). E3 T6.
/// </summary>
public sealed partial class StorageBucketInitializer(Func<IObjectStorage> storageFactory, ILogger<StorageBucketInitializer> logger) : BackgroundService
{
    public StorageBucketInitializer(IObjectStorage storage, ILogger<StorageBucketInitializer> logger)
        : this(() => storage, logger) { }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => InitializeAsync(stoppingToken);

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await storageFactory().EnsureBucketAsync(cancellationToken);
                return;
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested &&
                error is AmazonServiceException or HttpRequestException or OperationCanceledException)
            {
                if (attempt == 3)
                {
                    LogUnavailable(logger, error.GetType().Name);
                    return;
                }

                await Task.Delay(TimeSpan.FromSeconds(attempt), cancellationToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Media bucket could not be initialized ({ErrorType})")]
    private static partial void LogUnavailable(ILogger logger, string errorType);


}

public static class OrphanPolicy
{
    /// <summary>Only objects older than this are candidates: a fresh put may not have its row yet.</summary>
    public static readonly TimeSpan MinAge = TimeSpan.FromHours(24);

    public static readonly TimeSpan Interval = TimeSpan.FromHours(6);
    public const string Prefix = "uploads/";
    public const int BatchSize = 500;
}

/// <summary>
/// Deletes objects under <see cref="OrphanPolicy.Prefix"/> older than <see cref="OrphanPolicy.MinAge"/> that have
/// no upload row (a crash between put and insert). Checks rows in batches, in a new scope per batch. Logs counts only.
/// </summary>
public sealed partial class OrphanObjectCleanup(IServiceScopeFactory scopes, Func<IObjectStorage> storageFactory, TimeProvider clock, ILogger<OrphanObjectCleanup> logger)
    : BackgroundService
{
    public OrphanObjectCleanup(IServiceScopeFactory scopes, IObjectStorage storage, TimeProvider clock, ILogger<OrphanObjectCleanup> logger)
        : this(scopes, () => storage, clock, logger) { }

    /// <summary>One pass; returns how many objects were deleted. Public for tests.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow() - OrphanPolicy.MinAge;
        var batch = new List<string>(OrphanPolicy.BatchSize);
        var count = 0;
        var storage = storageFactory();
        await foreach (var item in storage.ListAsync(OrphanPolicy.Prefix, ct))
        {
            if (item.LastModified >= cutoff || !item.Key.StartsWith(OrphanPolicy.Prefix, StringComparison.Ordinal)) continue;

            batch.Add(item.Key);
            if (batch.Count == OrphanPolicy.BatchSize)
            {
                count += await DeleteUntrackedAsync(storage, batch, ct);
                batch.Clear();
            }
        }

        if (batch.Count > 0) count += await DeleteUntrackedAsync(storage, batch, ct);
        LogDeleted(logger, count);
        return count;
    }

    private async Task<int> DeleteUntrackedAsync(IObjectStorage storage, List<string> batch, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IUploadRepository>();
        var tracked = await repository.ExistingKeysAsync(batch, ct);
        var count = 0;
        foreach (var key in batch)
        {
            if (!tracked.Contains(key))
            {
                await storage.DeleteAsync(key, ct);
                count++;
            }
        }

        return count;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(OrphanPolicy.Interval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogFailed(logger, error.GetType().Name);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Media cleanup deleted {Count} untracked objects")]
    private static partial void LogDeleted(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Media cleanup failed ({ErrorType})")]
    private static partial void LogFailed(ILogger logger, string errorType);
}
