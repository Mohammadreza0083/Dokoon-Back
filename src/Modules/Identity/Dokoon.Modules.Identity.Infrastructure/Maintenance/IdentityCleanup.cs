// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Identity.Infrastructure.Maintenance;

public static class IdentityRetention
{
    /// <summary>OTP challenges whose expiry is older than this are deleted.</summary>
    public static readonly TimeSpan OtpChallenges = TimeSpan.FromHours(24);

    /// <summary>Sessions revoked, or whose refresh expired, longer ago than this are deleted.</summary>
    public static readonly TimeSpan Sessions = TimeSpan.FromDays(30);

    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    public const int BatchSize = 1000;
}

public sealed record CleanupResult(int OtpChallenges, int Sessions);

/// <summary>
/// Hourly, in batches of <see cref="IdentityRetention.BatchSize"/> until nothing is left, on its own context.
/// Times come from <see cref="TimeProvider"/>. Logs only the counts.
/// </summary>
public sealed class IdentityCleanup(IDbContextFactory<IdentityDbContext> contexts, TimeProvider clock, ILogger<IdentityCleanup> logger)
    : BackgroundService
{
    /// <summary>One full pass. Public for tests.</summary>
    public Task<CleanupResult> RunOnceAsync(CancellationToken ct) => throw new NotImplementedException();

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => throw new NotImplementedException();
}
