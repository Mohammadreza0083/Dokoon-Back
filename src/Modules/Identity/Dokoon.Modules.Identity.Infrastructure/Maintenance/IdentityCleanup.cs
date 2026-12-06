using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
public sealed partial class IdentityCleanup : BackgroundService
{
    private readonly TimeProvider clock;
    private readonly ILogger<IdentityCleanup> logger;
    private readonly IDbContextFactory<IdentityDbContext>? _contexts;
    private readonly IServiceScopeFactory? _scopes;

    private IdentityCleanup(TimeProvider clock, ILogger<IdentityCleanup> logger)
    {
        this.clock = clock;
        this.logger = logger;
    }

    public IdentityCleanup(IDbContextFactory<IdentityDbContext> contexts, TimeProvider clock, ILogger<IdentityCleanup> logger)
        : this(clock, logger) => _contexts = contexts;

    public IdentityCleanup(IServiceScopeFactory scopes, TimeProvider clock, ILogger<IdentityCleanup> logger)
        : this(clock, logger) => _scopes = scopes;

    /// <summary>One full pass. Public for tests.</summary>
    public async Task<CleanupResult> RunOnceAsync(CancellationToken ct)
    {
        if (_contexts is not null)
        {
            return await RunOnceAsync(_contexts, ct);
        }

        await using var scope = _scopes!.CreateAsyncScope();
        return await RunOnceAsync(scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>(), ct);
    }

    private async Task<CleanupResult> RunOnceAsync(IDbContextFactory<IdentityDbContext> contexts, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var otpCutoff = now - IdentityRetention.OtpChallenges;
        var sessionCutoff = now - IdentityRetention.Sessions;
        await using var db = await contexts.CreateDbContextAsync(ct);

        var oldChallenges = db.OtpChallenges.Where(challenge => challenge.ExpiresAt < otpCutoff)
            .OrderBy(challenge => challenge.ExpiresAt).ThenBy(challenge => challenge.Id).Take(IdentityRetention.BatchSize);
        var oldSessions = db.Sessions.Where(session => (session.RevokedAt ?? session.RefreshExpiresAt) < sessionCutoff)
            .OrderBy(session => session.RevokedAt ?? session.RefreshExpiresAt).ThenBy(session => session.Id).Take(IdentityRetention.BatchSize);

        var challenges = await DeleteBatchesAsync(
            token => db.OtpChallenges.Where(row => oldChallenges.Select(item => item.Id).Contains(row.Id)).ExecuteDeleteAsync(token), ct);
        var sessions = await DeleteBatchesAsync(
            token => db.Sessions.Where(row => oldSessions.Select(item => item.Id).Contains(row.Id)).ExecuteDeleteAsync(token), ct);

        await db.Set<Dokoon.Modules.Identity.Infrastructure.Admins.AdminSetupTokenRow>()
            .Where(token => token.ExpiresAt < otpCutoff).ExecuteDeleteAsync(ct);

        var otpSmsType = OutboxMessage.TypeNameOf(typeof(OtpSmsRequested));
        await db.Set<OutboxMessage>().Where(row => row.Type == otpSmsType && row.OccurredAt < otpCutoff).ExecuteDeleteAsync(ct);
        await db.Set<Dokoon.BuildingBlocks.Infrastructure.Inbox.InboxMessage>()
            .Where(row => row.Consumer == "identity.otp-sms" && row.ProcessedAt < otpCutoff).ExecuteDeleteAsync(ct);

        LogCleaned(logger, challenges, sessions);
        return new CleanupResult(challenges, sessions);
    }

    private static async Task<int> DeleteBatchesAsync(Func<CancellationToken, Task<int>> delete, CancellationToken ct)
    {
        var total = 0;
        int batch;
        do
        {
            batch = await delete(ct);
            total += batch;
        }
        while (batch == IdentityRetention.BatchSize);

        return total;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(IdentityRetention.Interval, clock);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogCleanupFailed(logger, error.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Identity cleanup removed {OtpCount} challenges and {SessionCount} sessions")]
    private static partial void LogCleaned(ILogger logger, int otpCount, int sessionCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Identity cleanup failed ({ErrorType})")]
    private static partial void LogCleanupFailed(ILogger logger, string errorType);
}
