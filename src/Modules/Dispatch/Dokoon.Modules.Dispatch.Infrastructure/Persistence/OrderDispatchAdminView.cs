using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

public sealed class OrderDispatchAdminView(DispatchDbContext db) : IOrderDispatchAdminView, IOrderDispatchSearchReader
{
    public async Task<IReadOnlyDictionary<Guid, AdminDispatchFacts>> GetAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
        => await db.DeliveryJobs.AsNoTracking().Where(job => orderIds.Contains(job.OrderId))
            .Select(job => new
            {
                job.OrderId,
                job.Wave,
                job.Status,
                job.SearchStartedAt,
                job.FirstCycleExhaustedAt,
                job.CustomerChoice,
                Assigned = job.CourierUserId != null && job.Status == JobStatus.Assigned,
                Unreachable = db.DeliveryIssues.Any(issue => issue.JobId == job.Id && issue.Kind == DeliveryIssue.Unreachable
                    && issue.CourierUserId == job.CourierUserId),
            }).ToDictionaryAsync(row => row.OrderId, row => new AdminDispatchFacts(row.Wave, row.Assigned, row.Unreachable,
                Search(row.Status, row.Wave, row.SearchStartedAt, row.FirstCycleExhaustedAt, row.CustomerChoice)), ct);

    public async Task<IReadOnlyDictionary<Guid, OrderDispatchSearch>> GetSearchesAsync(
        IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
        => await db.DeliveryJobs.AsNoTracking().Where(job => orderIds.Contains(job.OrderId)
                && job.SearchStartedAt != null && (job.Status != JobStatus.Canceled || job.CustomerChoice != null))
            .Select(job => new { job.OrderId, job.Status, job.Wave, job.SearchStartedAt, job.FirstCycleExhaustedAt, job.CustomerChoice })
            .ToDictionaryAsync(row => row.OrderId,
                row => Search(row.Status, row.Wave, row.SearchStartedAt, row.FirstCycleExhaustedAt, row.CustomerChoice)!, ct);

    private static OrderDispatchSearch? Search(JobStatus status, int wave, DateTimeOffset? startedAt, DateTimeOffset? exhaustedAt, string? choice)
    {
        if (startedAt is not { } started || (status == JobStatus.Canceled && choice is null))
        {
            return null;
        }

        return status is JobStatus.Assigned or JobStatus.Delivered
            ? new OrderDispatchSearch("FOUND", started)
            : exhaustedAt is not null ? new OrderDispatchSearch("NOT_FOUND", started, CustomerChoice: choice)
            : new OrderDispatchSearch("SEARCHING", started, wave);
    }
}
