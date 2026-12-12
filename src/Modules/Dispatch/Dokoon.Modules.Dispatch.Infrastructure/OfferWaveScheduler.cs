using System.Buffers.Binary;
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Application.Offers;
using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Dispatch.Infrastructure;

/// <summary>
/// Drives the offer waves: expires dead offers, widens the radius while nobody has a live offer,
/// reports a stuck job once and lets the waves continue. A per-job advisory lock keeps several
/// API instances from opening the same wave twice.
/// </summary>
public sealed partial class OfferWaveScheduler(
    IServiceScopeFactory scopes, TimeProvider clock, DispatchOptions options, ILogger<OfferWaveScheduler> logger)
    : BackgroundService
{
    public async Task RunOnceAsync(CancellationToken ct)
    {
        Guid[] due;
        await using (var scope = scopes.CreateAsyncScope())
        {
            due = (await scope.ServiceProvider.GetRequiredService<IDeliveryJobStore>().ListOfferingIdsAsync(ct)).ToArray();
        }

        foreach (var jobId in due)
        {
            await RunOneAsync(jobId, ct);
        }
    }

    private async Task RunOneAsync(Guid jobId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<DispatchDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await TryLockAsync(db, jobId, ct))
        {
            await transaction.RollbackAsync(ct);
            return;
        }

        var jobs = services.GetRequiredService<IDeliveryJobStore>();
        var job = await services.GetRequiredService<DeliveryJobStore>().LockByIdAsync(jobId, ct);
        if (job is not { Status: JobStatus.Offering })
        {
            await transaction.RollbackAsync(ct);
            return;
        }

        var orders = services.GetRequiredService<IOrderDispatchInfo>();
        var order = await orders.GetAsync(job.OrderId, ct);
        if (order is null)
        {
            await transaction.RollbackAsync(ct);
            return;
        }

        var notifier = services.GetRequiredService<ICourierNotifier>();
        var now = clock.GetUtcNow();
        var expired = job.ExpireOffers(now);
        IReadOnlyList<(Guid CourierUserId, OfferDto Offer)> created = [];
        if (!job.HasLiveOffers(now))
        {
            created = await services.GetRequiredService<OfferWaves>().PlanAsync(job, order, ct);
        }

        if (now - job.OpenedAt >= TimeSpan.FromMinutes(options.StuckAfterMinutes))
        {
            job.ReportStuck(Ids.New(), now);
        }

        await jobs.SaveAsync(ct);
        await transaction.CommitAsync(ct);

        foreach (var offer in expired)
        {
            await notifier.OfferRevokedAsync(offer.CourierUserId, offer.Id, "expired", ct);
        }

        foreach (var (courierUserId, offer) in created)
        {
            await notifier.OfferCreatedAsync(courierUserId, offer, ct);
        }
    }

    private static async Task<bool> TryLockAsync(DispatchDbContext db, Guid jobId, CancellationToken ct)
    {
        var key = BinaryPrimitives.ReadInt64BigEndian(jobId.ToByteArray());
        return await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({key}) AS \"Value\"").SingleAsync(ct);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.WaveTickSeconds), clock);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Offer wave sweep failed ({ErrorType})")]
    private partial void LogFailed(string errorType);
}
