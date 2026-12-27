using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

public sealed class OrderDispatchAdminView(DispatchDbContext db) : IOrderDispatchAdminView
{
    public async Task<IReadOnlyDictionary<Guid, AdminDispatchFacts>> GetAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
        => await db.DeliveryJobs.AsNoTracking().Where(job => orderIds.Contains(job.OrderId))
            .Select(job => new
            {
                job.OrderId,
                job.Wave,
                Assigned = job.CourierUserId != null && job.Status == JobStatus.Assigned,
                Unreachable = db.DeliveryIssues.Any(issue => issue.JobId == job.Id && issue.Kind == DeliveryIssue.Unreachable
                    && issue.CourierUserId == job.CourierUserId),
            }).ToDictionaryAsync(row => row.OrderId, row => new AdminDispatchFacts(row.Wave, row.Assigned, row.Unreachable), ct);
}
