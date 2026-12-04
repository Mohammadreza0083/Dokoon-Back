// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.Modules.Media.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Media.Infrastructure;

/// <summary>
/// Creates the bucket at start-up (deploy), retrying a few times while storage comes up; failing to reach
/// storage is logged, not fatal (uploads then fail with 503 until it is back). E3 T6.
/// </summary>
public sealed class StorageBucketInitializer(IObjectStorage storage, ILogger<StorageBucketInitializer> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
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
public sealed class OrphanObjectCleanup(IServiceScopeFactory scopes, IObjectStorage storage, TimeProvider clock, ILogger<OrphanObjectCleanup> logger)
    : BackgroundService
{
    /// <summary>One pass; returns how many objects were deleted. Public for tests.</summary>
    public Task<int> RunOnceAsync(CancellationToken ct) => throw new NotImplementedException();

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => throw new NotImplementedException();
}
