using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

public sealed class CourierActivityReader(DispatchDbContext db) : ICourierActivityReader
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    public async Task<IReadOnlyCollection<Guid>> OnlineCourierIdsAsync(CancellationToken ct)
        => await db.CourierPresence.Where(row => row.Online).Select(row => row.Id).ToArrayAsync(ct);

    public async Task<CourierActivity> GetAsync(Guid courierUserId, DateTimeOffset through, CancellationToken ct)
    {
        var today = TimeZoneInfo.ConvertTime(through, Tehran).Date;
        var startsAt = TimeZoneInfo.ConvertTimeToUtc(today, Tehran);
        var online = await db.CourierPresence.AnyAsync(row => row.Id == courierUserId && row.Online, ct);
        var earned = await db.DeliveryJobs.Where(job => job.CourierUserId == courierUserId
                && job.Status == JobStatus.Delivered && job.DeliveredAt >= startsAt && job.DeliveredAt <= through)
            .GroupBy(_ => 1).Select(group => new { Trips = group.Count(), Earn = group.Sum(job => job.EarnToman) })
            .SingleOrDefaultAsync(ct);
        return new CourierActivity(online, earned?.Trips ?? 0, earned?.Earn ?? 0);
    }
}
