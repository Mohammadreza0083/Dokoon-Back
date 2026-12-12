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
public sealed class CourierDirectory(OnboardingDbContext db) : ICourierDirectory
{
    public async Task<bool> CanWorkAsync(Guid userId, CancellationToken ct)
    {
        var courier = await db.Couriers.AsNoTracking().SingleOrDefaultAsync(row => row.UserId == userId, ct);
        if (courier is null)
        {
            return false;
        }

        // Expired documents do not block (owner decision): approval alone decides.
        return courier.FleetId is null && courier.Status == CourierStatus.Approved;
    }

    public async Task<CourierCard?> CardAsync(Guid userId, CancellationToken ct)
    {
        var courier = await db.Couriers.AsNoTracking().SingleOrDefaultAsync(row => row.UserId == userId, ct);
        return courier is null
            ? null
            : new CourierCard(courier.Name, courier.VehicleType == VehicleType.Car ? "car" : "motorcycle", courier.FleetId);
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
                && row.ExpiresAt <= through)
            .Select(row => new Dokoon.Modules.Onboarding.Application.ExpiringCourierDocument(
                row.OwnerUserId, row.DocTypeId, row.ExpiresAt!.Value, row.LastExpiryNotice))
            .ToListAsync(ct);

    public async Task RecordNoticeAsync(CourierDocumentExpiring notice, CancellationToken ct)
    {
        var document = await db.PartnerDocuments.SingleAsync(
            row => row.OwnerUserId == notice.UserId && row.DocTypeId == notice.DocTypeId && row.Kind == DocumentOwner.Courier, ct);
        document.RecordExpiryNotice(notice);
        await db.SaveChangesAsync(ct);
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
