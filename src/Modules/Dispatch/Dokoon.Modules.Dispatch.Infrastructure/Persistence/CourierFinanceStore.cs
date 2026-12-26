using Dokoon.Modules.Dispatch.Application.Finance;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

public sealed class CourierFinanceStore(DispatchDbContext db) : ICourierFinanceStore, ICourierCashReader
{
    private const int SettlementPageSize = 52;

    public async Task<IReadOnlyList<CourierDeliveryIncome>> DeliveriesAsync(
        Guid courierId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
        => await CompletedBy(courierId, end)
            .Where(job => job.DeliveredAt >= start)
            .Select(job => new CourierDeliveryIncome(job.AssignedAt ?? job.DeliveredAt!.Value,
                job.DeliveredAt!.Value, job.EarnToman))
            .ToArrayAsync(ct);

    public async Task<CourierOpenBalance> OpenBalanceAsync(Guid courierId, DateTimeOffset through, CancellationToken ct)
    {
        var paidLines = from line in db.CourierSettlementDeliveries
                        join settlement in db.CourierSettlements on line.SettlementId equals settlement.Id
                        where settlement.PaidAt <= through
                        select new { line.DeliveryJobId, settlement.BeneficiaryId, settlement.IsFleet };

        return await CompletedBy(courierId, through)
            .Where(job => !paidLines.Any(line => line.DeliveryJobId == job.Id
                && line.IsFleet == (job.FleetId != null)
                && line.BeneficiaryId == (job.FleetId ?? courierId)))
            .GroupBy(_ => 1)
            .Select(group => new CourierOpenBalance(
                group.Sum(job => job.FleetId == null ? job.EarnToman : 0),
                group.Sum(job => job.FleetId == null && job.CashOrder ? job.CashCollectedToman ?? 0 : 0),
                group.Sum(job => job.CashOrder ? job.CashCollectedToman ?? 0 : 0)))
            .SingleOrDefaultAsync(ct) ?? new CourierOpenBalance(0, 0, 0);
    }

    public async Task<long> CashHeldAsync(Guid courierUserId, DateTimeOffset through, CancellationToken ct)
        => (await OpenBalanceAsync(courierUserId, through, ct)).CashHeld;

    public async Task<IReadOnlyList<CourierSettlementDto>> SettlementsAsync(Guid beneficiaryId, bool isFleet, CancellationToken ct)
        => await db.CourierSettlements.AsNoTracking()
            .Where(row => row.BeneficiaryId == beneficiaryId && row.IsFleet == isFleet)
            .OrderByDescending(row => row.PeriodStart)
            .ThenByDescending(row => row.Id)
            .Take(SettlementPageSize)
            .Select(row => new CourierSettlementDto(row.Id, row.PeriodStart, row.PeriodEnd,
                row.Amount, row.PaidAt == null ? "pending" : "paid", row.PaidAt, row.ShebaMasked))
            .ToArrayAsync(ct);

    private IQueryable<DeliveryJob> CompletedBy(Guid courierId, DateTimeOffset end)
        => db.DeliveryJobs.AsNoTracking()
            .Where(job => job.CourierUserId == courierId && job.Status == JobStatus.Delivered && job.DeliveredAt <= end);
}
