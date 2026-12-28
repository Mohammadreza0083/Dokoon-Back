using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dokoon.Modules.Onboarding.Infrastructure.Partners;

/// <summary>See <see cref="ICourierDirectory"/>; the fleet rules arrive with B-30.</summary>
public sealed class CourierDirectory(OnboardingDbContext db) : ICourierDirectory, IAdminCourierDirectory
{
    public Task<Guid?> ResolveUserIdAsync(Guid courierId, CancellationToken ct)
        => db.Couriers.AsNoTracking().Where(row => row.Id == courierId && row.Status == CourierStatus.Approved)
            .Select(row => (Guid?)row.UserId).SingleOrDefaultAsync(ct);

    public async Task<bool> CanWorkAsync(Guid userId, CancellationToken ct)
    {
        var courier = await db.Couriers.AsNoTracking().SingleOrDefaultAsync(row => row.UserId == userId, ct);
        if (courier is null)
        {
            return false;
        }

        // Expired documents do not block (owner decision).
        if (courier.FleetId is not { } fleetId)
        {
            return courier.Status == CourierStatus.Approved;
        }

        var fleet = await db.Fleets.AsNoTracking().SingleOrDefaultAsync(row => row.Id == fleetId, ct);
        return courier.Status == CourierStatus.Approved && courier.IsActiveInFleet && fleet is { Status: FleetStatus.Active };
    }

    public async Task<CourierCard?> CardAsync(Guid userId, CancellationToken ct)
    {
        var courier = await db.Couriers.AsNoTracking().SingleOrDefaultAsync(row => row.UserId == userId, ct);
        if (courier is null) return null;
        var rate = courier.FleetId is { } fleetId
            ? await db.Fleets.AsNoTracking().Where(fleet => fleet.Id == fleetId).Select(fleet => fleet.CommissionRate).SingleOrDefaultAsync(ct)
            : null;
        return new CourierCard(courier.Name, courier.VehicleType == VehicleType.Car ? "car" : "motorcycle", courier.FleetId, rate);
    }
}

/// <summary>See <see cref="Dokoon.Modules.Onboarding.Application.ICourierDocumentExpiryStore"/>.</summary>
public sealed class CourierDocumentExpiryStore(OnboardingDbContext db) : Dokoon.Modules.Onboarding.Application.ICourierDocumentExpiryStore
{
    public async Task<IReadOnlyList<Dokoon.Modules.Onboarding.Application.ExpiringCourierDocument>> ApprovedExpiringByAsync(
        DateOnly through, CancellationToken ct)
        => await db.PartnerDocuments.AsNoTracking()
            .Where(row => row.Kind == DocumentOwner.Courier
                && row.Status == PartnerDocumentStatus.Approved
                && row.ExpiresAt != null
                && row.ExpiresAt <= through
                // The expired notice is final: nothing is sent after it, so the row leaves the scan.
                && (row.LastExpiryNotice == null || row.LastExpiryNotice != "expired"))
            .Select(row => new Dokoon.Modules.Onboarding.Application.ExpiringCourierDocument(
                row.OwnerUserId, row.DocTypeId, row.ExpiresAt!.Value, row.LastExpiryNotice))
            .ToListAsync(ct);

    /// <summary>
    /// The row is locked before the read-check-write, so two instances (or a restart that overlaps
    /// the previous run) cannot record the same stage twice: the second one waits, sees the stored
    /// stage and publishes nothing. The stage update and its outbox event commit together.
    /// </summary>
    public async Task RecordNoticeAsync(CourierDocumentExpiring notice, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var rows = await db.PartnerDocuments
            .FromSqlInterpolated($"""
                SELECT * FROM onboarding.partner_documents
                WHERE owner_user_id = {notice.UserId}
                  AND doc_type_id = {notice.DocTypeId}
                  AND kind = 'Courier'
                FOR UPDATE
                """)
            .ToListAsync(ct);
        var document = rows.SingleOrDefault();
        if (document is null || string.Equals(document.LastExpiryNotice, notice.Stage, StringComparison.Ordinal))
        {
            return;
        }

        document.RecordExpiryNotice(notice);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}

/// <summary>Runs the expiry scan once a day (and once at start-up). It only publishes notices.</summary>
public sealed partial class CourierDocumentExpiryJob(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<CourierDocumentExpiryJob>? logger = null) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider
                    .GetRequiredService<Dokoon.Modules.Onboarding.Application.CourierDocumentExpiryScanner>()
                    .ScanOnceAsync(stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogScanFailed(logger ?? NullLogger<CourierDocumentExpiryJob>.Instance, error.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Courier document expiry scan failed ({ErrorType})")]
    private static partial void LogScanFailed(ILogger logger, string errorType);
}
