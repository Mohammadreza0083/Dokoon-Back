using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Dispatch.Application.History;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

/// <summary>
/// Finished jobs the courier owns: delivered, cancelled after he was assigned, or withdrawn by him
/// (the accepted offer keeps the withdrawal marker after the job returns to the offering pool).
/// </summary>
public sealed class CourierHistoryStore(DispatchDbContext db) : ICourierHistoryStore
{
    public async Task<IReadOnlyList<CourierHistoryRow>> ListAsync(Guid courierUserId, CursorPosition? after, int take,
        CancellationToken ct)
    {
        var withdrawn = db.DeliveryOffers.AsNoTracking()
            .Where(offer => offer.CourierUserId == courierUserId && offer.WithdrawnAt != null)
            .Select(offer => offer.JobId);

        var source = db.DeliveryJobs.AsNoTracking()
            .Where(job => withdrawn.Contains(job.Id)
                || (job.CourierUserId == courierUserId
                    && (job.Status == JobStatus.Delivered || job.Status == JobStatus.Canceled)));

        if (after is { } cursor)
        {
            source = source.Where(job =>
                (job.DeliveredAt ?? job.CanceledAt ?? job.AssignedAt ?? job.OpenedAt) < cursor.SortKey
                || ((job.DeliveredAt ?? job.CanceledAt ?? job.AssignedAt ?? job.OpenedAt) == cursor.SortKey
                    && job.Id.CompareTo(cursor.Id) < 0));
        }

        var rows = await source
            .OrderByDescending(job => job.DeliveredAt ?? job.CanceledAt ?? job.AssignedAt ?? job.OpenedAt)
            .ThenByDescending(job => job.Id)
            .Take(take)
            .Select(job => new
            {
                job.Id,
                job.OrderId,
                job.Status,
                job.EarnToman,
                job.CashOrder,
                job.CashCollectedToman,
                At = job.DeliveredAt ?? job.CanceledAt ?? job.AssignedAt ?? job.OpenedAt,
                Withdrawn = withdrawn.Contains(job.Id),
            })
            .ToArrayAsync(ct);

        return rows.Select(row => new CourierHistoryRow(
            row.Id,
            row.OrderId,
            row.Withdrawn ? "withdrawn" : row.Status == JobStatus.Delivered ? "done" : "cancelled",
            row.Status == JobStatus.Delivered ? row.EarnToman : 0,
            row.CashOrder,
            row.Status == JobStatus.Delivered ? row.CashCollectedToman : null,
            row.At)).ToArray();
    }
}
