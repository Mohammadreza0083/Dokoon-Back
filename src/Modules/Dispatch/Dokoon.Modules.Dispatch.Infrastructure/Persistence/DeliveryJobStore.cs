using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;


public sealed class DeliveryJobStore(DispatchDbContext db, IOptions<DispatchOptions> options) : IDeliveryJobStore
{
    public Task<DeliveryJob?> GetAsync(Guid orderId, CancellationToken ct)
        => db.DeliveryJobs.Include(job => job.Offers).SingleOrDefaultAsync(job => job.OrderId == orderId, ct);

    public Task<DeliveryJob?> GetByIdAsync(Guid jobId, CancellationToken ct)
        => db.DeliveryJobs.Include(job => job.Offers).SingleOrDefaultAsync(job => job.Id == jobId, ct);

    public async Task<DeliveryJob?> LockByOfferIdAsync(Guid offerId, CancellationToken ct)
    {
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT job.id AS "Value"
            FROM dispatch.delivery_jobs job
            JOIN dispatch.delivery_offers offer ON offer.job_id = job.id
            WHERE offer.id = {offerId}
            FOR UPDATE OF job
            """).ToListAsync(ct);
        return ids.Count == 0 ? null : await GetByIdAsync(ids[0], ct);
    }

    public Task<DeliveryOffer?> GetOfferAsync(Guid offerId, CancellationToken ct)
        => db.DeliveryOffers.AsNoTracking().SingleOrDefaultAsync(offer => offer.Id == offerId, ct);

    public Task<DeliveryJob?> GetAssignedForCourierAsync(Guid courierUserId, CancellationToken ct)
        => db.DeliveryJobs.Include(job => job.Offers)
            .SingleOrDefaultAsync(job => job.CourierUserId == courierUserId && job.Status == JobStatus.Assigned, ct);

    public async Task<IReadOnlyList<Guid>> ListOfferingIdsAsync(DateTimeOffset now, CancellationToken ct)
        => await db.DeliveryJobs.AsNoTracking().Where(job => job.Status == JobStatus.Offering
            && (job.SearchDueAt == null || job.SearchDueAt <= now)
            && (job.WaveEndsAt == null || job.WaveEndsAt <= now))
            .OrderBy(job => job.OpenedAt).Select(job => job.Id).ToArrayAsync(ct);

    public async Task<IReadOnlyList<DeliveryOffer>> ListPendingForCourierAsync(Guid courierUserId, DateTimeOffset now,
        CancellationToken ct)
        => await db.DeliveryOffers.AsNoTracking().Include(offer => offer.Job)
            .Where(offer => offer.CourierUserId == courierUserId && offer.Status == OfferStatus.Pending && offer.ExpiresAt > now)
            .OrderBy(offer => offer.ExpiresAt).ThenBy(offer => offer.Id).Take(options.Value.WaveSize).ToArrayAsync(ct);

    public Task<DeliveryJob?> ReadAssignedForCourierAsync(Guid orderId, Guid courierUserId, CancellationToken ct)
        => db.DeliveryJobs.AsNoTracking().SingleOrDefaultAsync(job => job.OrderId == orderId
            && job.CourierUserId == courierUserId && job.Status == JobStatus.Assigned, ct);

    public async Task<DeliveryJob?> LockForCourierAsync(Guid orderId, Guid courierUserId, CancellationToken ct,
        bool includeDelivered = false)
    {
        // The command unit of work holds the row lock through its outbox and presence writes.
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM dispatch.delivery_jobs
            WHERE order_id = {orderId} AND courier_user_id = {courierUserId}
              AND (status = 'assigned' OR ({includeDelivered} AND status = 'delivered'))
            FOR UPDATE
            """).ToListAsync(ct);
        return ids.Count == 0 ? null : await GetByIdAsync(ids[0], ct);
    }

    public async Task<DeliveryJob?> LockByOrderIdAsync(Guid orderId, CancellationToken ct)
    {
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM dispatch.delivery_jobs WHERE order_id = {orderId} FOR UPDATE
            """).ToListAsync(ct);
        return ids.Count == 0 ? null : await GetByIdAsync(ids[0], ct);
    }

    public async Task<DeliveryJob?> LockByIdAsync(Guid jobId, CancellationToken ct)
    {
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM dispatch.delivery_jobs WHERE id = {jobId} FOR UPDATE
            """).ToListAsync(ct);
        return ids.Count == 0 ? null : await GetByIdAsync(ids[0], ct);
    }

    public Task<bool> HasRecentUnreachableAsync(Guid jobId, DateTimeOffset after, CancellationToken ct)
        => db.DeliveryIssues.AnyAsync(issue => issue.JobId == jobId && issue.Kind == DeliveryIssue.Unreachable
            && issue.CreatedAt > after, ct);

    public void Add(DeliveryIssue issue) => db.DeliveryIssues.Add(issue);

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
