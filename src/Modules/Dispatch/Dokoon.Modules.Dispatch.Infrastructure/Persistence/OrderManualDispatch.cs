using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

public sealed class OrderManualDispatch(DispatchDbContext db, DeliveryJobStore jobs, IAdminCourierDirectory adminCouriers,
    ICourierDirectory couriers, IOrderDispatchInfo orders, IServiceAreaQuery serviceAreas, IUserDirectory users,
    DispatchOptions options, TimeProvider clock, ICourierEarningPolicy earnings) : IOrderManualDispatch
{
    private static readonly Error CourierTaken = new("COURIER_TAKEN",
        "The courier or the order is no longer available for assignment.", ErrorKind.Conflict);

    public async Task<Result<ManualCourierAssignment>> AssignAsync(Guid orderId, Guid cityId, Guid courierId, CancellationToken ct)
    {
        if (await adminCouriers.ResolveUserIdAsync(courierId, ct) is not { } courierUserId
            || !await couriers.CanWorkAsync(courierUserId, ct))
        {
            return CourierTaken;
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var job = await jobs.LockByOrderIdAsync(orderId, ct);
        if (job is null || await orders.GetAsync(orderId, ct) is not { Fulfillment: "delivery", CourierMode: "loghmechi" } order
            || (order.Status != "READY" && (order.Status != "PREPARING" || job.FirstCycleExhaustedAt is null)))
        {
            return CourierTaken;
        }

        var card = await couriers.CardAsync(courierUserId, ct);
        var personalPhone = await users.PhoneOfAsync(courierUserId, ct);
        var now = clock.GetUtcNow();
        var presence = await db.CourierPresence.SingleOrDefaultAsync(row => row.Id == courierUserId, ct);
        if (card is null || presence is not { Online: true, Location: { } location }
            || !presence.IsFresh(now, TimeSpan.FromSeconds(options.LocationFreshSeconds))
            || await serviceAreas.CityAtAsync(location, ct) != cityId)
        {
            return CourierTaken;
        }

        var phone = personalPhone ?? string.Empty;
        var masked = phone.Length >= 8 ? phone[..4] + "***" + phone[^4..] : string.Empty;
        var response = new ManualCourierAssignment(courierUserId, card.Name, masked);
        if (job.CourierUserId == courierUserId && job.Status == JobStatus.Assigned)
        {
            return response;
        }

        if (presence.ActiveJobId is not null)
        {
            return CourierTaken;
        }

        if (job.CourierUserId is { } previous)
        {
            var previousPresence = await db.CourierPresence.SingleOrDefaultAsync(row => row.Id == previous, ct);
            if (previousPresence?.ActiveJobId == job.Id)
            {
                previousPresence.Free();
            }
        }

        if (!job.AssignManually(courierUserId, now))
        {
            return CourierTaken;
        }

        presence.Occupy(job.Id);
        job.SnapshotCommission(await earnings.RateForAsync(card, ct));
        job.AnnounceAssignment(Ids.New(), now, card.FleetId, card.Name, phone);
        job.RevokePending(Guid.Empty, now);
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return CourierTaken;
        }

        return response;
    }
}
