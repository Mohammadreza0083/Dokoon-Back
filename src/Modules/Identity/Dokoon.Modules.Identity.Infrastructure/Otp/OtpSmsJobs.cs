using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Hangfire;
using Hangfire.AspNetCore;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>Queues only the outbox ID after commit. Hangfire does not store the phone or the code.</summary>
public sealed class OtpSmsJobEnqueuer(IBackgroundJobClient jobs) : IIntegrationEventConsumer<OtpSmsRequested>
{
    public Task HandleAsync(OtpSmsRequested integrationEvent, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        jobs.Enqueue<OtpSmsJob>(job => job.SendAsync(integrationEvent.EventId, CancellationToken.None));
        return Task.CompletedTask;
    }
}

/// <summary>Retries provider failures while the challenge is current and usable.</summary>
public sealed class OtpSmsJob(IdentityDbContext db, InboxGuard<IdentityDbContext> inbox, OtpSmsConsumer delivery, TimeProvider clock)
{
    private const string Consumer = "identity.otp-sms";
    internal const string QueueName = "otp";

    [Queue(QueueName)]
    [AutomaticRetry(Attempts = 3, DelaysInSeconds = new[] { 5, 10, 20 }, OnAttemptsExceeded = AttemptsExceededAction.Fail)]
    public async Task SendAsync(Guid eventId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var type = OutboxMessage.TypeNameOf(typeof(OtpSmsRequested));
        // Wait for the dispatch transaction before consuming or clearing its payload.
        var rows = await db.Set<OutboxMessage>().FromSqlInterpolated(
            $"SELECT * FROM identity.outbox_messages WHERE id = {eventId} AND type = {type} FOR UPDATE").ToListAsync(ct);
        var row = rows.SingleOrDefault();
        if (row?.ProcessedAt is null || !await inbox.TryMarkProcessedAsync(eventId, Consumer, ct))
        {
            return;
        }

        var message = JsonSerializer.Deserialize<OtpSmsRequested>(row.Payload);
        if (message is not null)
        {
            var challenge = await db.OtpChallenges.AsNoTracking().Where(row => row.Phone == message.Phone)
                .OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).FirstOrDefaultAsync(ct);
            if (challenge?.Id == message.ChallengeId && challenge.EnsureCanBeTried(clock.GetUtcNow()).IsSuccess)
            {
                await delivery.HandleAsync(message, ct);
            }
        }

        row.Payload = "{}";
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}

public static class OtpSmsJobStorage
{
    public const string InstallArgument = "--install-otp-jobs";

    internal static void AddOtpSmsJobs(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<JobStorage>(_ =>
        {
            var connection = configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required.");
            var options = new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = false, QueuePollInterval = TimeSpan.FromSeconds(1) };
            return new PostgreSqlStorage(new NpgsqlConnectionFactory(connection, options), options);
        });
        services.AddSingleton<JobActivator>(sp => new AspNetCoreJobActivator(sp.GetRequiredService<IServiceScopeFactory>()));
        services.AddHangfire(config => config.UseSimpleAssemblyNameTypeSerializer().UseRecommendedSerializerSettings());
        services.AddHangfireServer(options =>
        {
            options.Queues = [OtpSmsJob.QueueName];
            options.WorkerCount = 2;
            options.SchedulePollingInterval = TimeSpan.FromSeconds(1);
        });
        services.AddScoped<OtpSmsConsumer>();
        services.AddScoped<IIntegrationEventConsumer<OtpSmsRequested>, OtpSmsJobEnqueuer>();
    }

    /// <summary>Run with the migrations role. The API role only needs the usual row permissions.</summary>
    public static async Task InstallAsync(string connectionString, CancellationToken ct = default)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        PostgreSqlObjectsInstaller.Install(connection);
    }
}
