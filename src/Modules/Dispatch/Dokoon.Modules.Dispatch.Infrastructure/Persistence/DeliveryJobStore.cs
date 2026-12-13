using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;


public sealed class DeliveryJobStore(DispatchDbContext db) : IDeliveryJobStore
{
    public Task<DeliveryJob?> GetAsync(Guid orderId, CancellationToken ct)
        => db.DeliveryJobs.Include(job => job.Offers).SingleOrDefaultAsync(job => job.OrderId == orderId, ct);

    public Task<DeliveryJob?> GetByIdAsync(Guid jobId, CancellationToken ct)
        => db.DeliveryJobs.Include(job => job.Offers).SingleOrDefaultAsync(job => job.Id == jobId, ct);

    public Task<DeliveryJob?> GetByOfferIdAsync(Guid offerId, CancellationToken ct)
        => db.DeliveryJobs.Include(job => job.Offers).SingleOrDefaultAsync(job => job.Offers.Any(offer => offer.Id == offerId), ct);

    public Task<DeliveryOffer?> GetOfferAsync(Guid offerId, CancellationToken ct)
        => db.DeliveryOffers.AsNoTracking().SingleOrDefaultAsync(offer => offer.Id == offerId, ct);

    public Task<DeliveryJob?> GetAssignedForCourierAsync(Guid courierUserId, CancellationToken ct)
        => db.DeliveryJobs.Include(job => job.Offers)
            .SingleOrDefaultAsync(job => job.CourierUserId == courierUserId && job.Status == JobStatus.Assigned, ct);

    public async Task<IReadOnlyList<Guid>> ListOfferingIdsAsync(CancellationToken ct)
        => await db.DeliveryJobs.AsNoTracking().Where(job => job.Status == JobStatus.Offering)
            .OrderBy(job => job.OpenedAt).Select(job => job.Id).ToArrayAsync(ct);

    public async Task<IReadOnlyList<DeliveryOffer>> ListPendingForCourierAsync(Guid courierUserId, DateTimeOffset now,
        CancellationToken ct)
        => await db.DeliveryOffers.AsNoTracking().Include(offer => offer.Job)
            .Where(offer => offer.CourierUserId == courierUserId && offer.Status == OfferStatus.Pending && offer.ExpiresAt > now)
            .OrderBy(offer => offer.ExpiresAt).ToArrayAsync(ct);

    public void Add(DeliveryJob job) => db.DeliveryJobs.Add(job);

    public async Task<IReadOnlyList<Guid>> RevokePendingForCourierAsync(Guid courierUserId, DateTimeOffset now,
        CancellationToken ct)
    {
        var offers = await db.DeliveryOffers
            .Where(offer => offer.CourierUserId == courierUserId && offer.Status == OfferStatus.Pending)
            .ToArrayAsync(ct);
        foreach (var offer in offers)
        {
            offer.Revoke(now);
        }

        return offers.Select(offer => offer.Id).ToArray();
    }

    public async Task<AssignOutcome> TryAssignAsync(Guid jobId, Guid courierUserId, DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            // One conditional update settles the race: whoever sets offering to assigned first wins.
            var rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dispatch.delivery_jobs
                SET status = 'assigned', courier_user_id = {courierUserId}, stage = 'to_rest', assigned_at = {now}
                WHERE id = {jobId} AND status = 'offering'
                """, ct);
            return rows == 0 ? AssignOutcome.Unavailable : AssignOutcome.Assigned;
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            // ux_jobs_active_courier: this courier already holds an assigned job.
            return AssignOutcome.Busy;
        }
    }

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
