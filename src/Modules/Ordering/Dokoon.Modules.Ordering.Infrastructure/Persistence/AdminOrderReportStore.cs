using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Ordering.Application.Admin;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

public sealed class AdminOrderReportStore(OrderingDbContext db) : IAdminOrderReportStore
{
    private static readonly Error AlreadyResolved = new("ORDER_REPORT_RESOLVED", "The order report is already resolved.", ErrorKind.Conflict);

    public async Task<IReadOnlyList<AdminOrderReport>> ListAsync(Guid? cityId, CursorPosition? cursor, int take, CancellationToken ct)
    {
        var query = Scoped(cityId).AsNoTracking();
        if (cursor is { } position)
        {
            query = query.Where(row => row.At < position.SortKey
                || (row.At == position.SortKey && row.Id.CompareTo(position.Id) < 0));
        }

        return await query.OrderByDescending(row => row.At).ThenByDescending(row => row.Id)
            .Take(take).Select(row => new AdminOrderReport(row.Id, row.OrderId, row.At, row.Text, row.ResolvedAt != null))
            .ToArrayAsync(ct);
    }

    public async Task<Result> ResolveAsync(Guid id, Guid? cityId, string reason, DateTimeOffset now, CancellationToken ct)
    {
        var report = await Scoped(cityId).SingleOrDefaultAsync(row => row.Id == id, ct);
        if (report is null)
        {
            return CommonErrors.NotFound;
        }

        if (report.ResolvedAt is not null)
        {
            return AlreadyResolved;
        }

        report.ResolvedAt = now;
        report.ResolutionReason = reason;
        return Result.Success();
    }

    private IQueryable<OrderReportEntry> Scoped(Guid? cityId)
        => from report in db.OrderReports
           join order in db.Orders on report.OrderId equals order.Id
           where cityId == null || order.Address.CityId == cityId
           select report;
}
