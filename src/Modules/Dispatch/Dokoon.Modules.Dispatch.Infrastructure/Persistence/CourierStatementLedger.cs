using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Dispatch.Domain.Finance;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

public sealed class CourierStatementLedger(DispatchDbContext db, IOrderDispatchCityLookup cities) : ICourierStatementLedger
{
    // List requests are validated at 100 rows; the spreadsheet export reads its whole bounded set at once.
    private const int MaximumPageSize = 1_000;

    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    private static readonly Error AlreadyFrozen = new("STATEMENT_ALREADY_FROZEN",
        "The eligible deliveries were already frozen or claimed by another statement.", ErrorKind.Conflict);

    public async Task<Result<CourierStatementSnapshot>> FreezeAsync(CourierStatementFreeze request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = request.Now.ToUniversalTime();
        var localToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Tehran).DateTime);
        if (request.BeneficiaryId == Guid.Empty || request.CityId == Guid.Empty || request.ActorUserId == Guid.Empty
            || request.PeriodStart.DayOfWeek != DayOfWeek.Saturday || localToday.DayNumber - request.PeriodStart.DayNumber < 7
            || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
        {
            return new Error("STATEMENT_INVALID", "A completed Tehran week, beneficiary, city and reason are required.",
                ErrorKind.Validation);
        }

        var from = AtStartOfDay(request.PeriodStart);
        var through = AtStartOfDay(request.PeriodStart.AddDays(7));
        var candidates = db.DeliveryJobs.AsNoTracking()
            .Where(job => job.Status == JobStatus.Delivered && job.DeliveredAt >= from && job.DeliveredAt < through
                && job.DeliveredAt <= now && !db.CourierSettlementDeliveries.Any(line => line.DeliveryJobId == job.Id));
        candidates = request.IsFleet
            ? candidates.Where(job => job.FleetId == request.BeneficiaryId)
            : candidates.Where(job => job.FleetId == null && job.CourierUserId == request.BeneficiaryId);
        var deliveries = await candidates
            .Select(job => new { job.Id, job.OrderId, Earnings = job.EarnToman, Cash = job.CashCollectedToman ?? 0 })
            .ToArrayAsync(ct);
        var orderIds = deliveries.Select(row => row.OrderId).ToArray();
        HashSet<Guid> cityOrders = orderIds.Length == 0 ? [] : (await cities.OrderIdsInCityAsync(orderIds, request.CityId, ct)).ToHashSet();
        var lines = deliveries.Where(row => cityOrders.Contains(row.OrderId))
            .Select(row => new CourierStatementLine(row.Id, row.Earnings, row.Cash)).ToArray();
        if (lines.Length == 0 && await Scoped(request.CityId).AnyAsync(row => row.BeneficiaryId == request.BeneficiaryId
            && row.IsFleet == request.IsFleet && row.PeriodStart == request.PeriodStart, ct))
        {
            return AlreadyFrozen;
        }

        var frozen = CourierSettlement.Freeze(request.BeneficiaryId, request.IsFleet, request.CityId, request.PeriodStart,
            request.ActorUserId, now, request.Reason.Trim(), lines);
        if (frozen.IsFailure)
        {
            return frozen.Error;
        }

        var statement = frozen.Value;
        statement.UsePayoutAccount(request.PayoutAccountId);
        var entries = lines.Select(line => new CourierSettlementDelivery(line.DeliveryJobId, statement.Id,
            line.Earnings, line.CashCollected)).ToArray();
        db.CourierSettlements.Add(statement);
        db.CourierSettlementDeliveries.AddRange(entries);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            foreach (var entry in entries)
            {
                db.Entry(entry).State = EntityState.Detached;
            }

            db.Entry(statement).State = EntityState.Detached;
            return AlreadyFrozen;
        }

        return ToSnapshot(statement);
    }

    public async Task<CourierStatementPage> ListAsync(Guid? scopeCityId, string? status, string? search, int page, int pageSize,
        CancellationToken ct)
    {
        var query = Scoped(scopeCityId).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            if (!Guid.TryParse(search.Trim(), out var id))
            {
                return new CourierStatementPage(0, []);
            }

            query = query.Where(row => row.Id == id || row.BeneficiaryId == id);
        }

        query = status switch
        {
            "paid" => query.Where(row => row.PaidAt != null),
            "pending" => query.Where(row => row.PaidAt == null && row.Amount >= 0),
            "debtor" => query.Where(row => row.Amount < 0),
            _ => query,
        };

        int count = await query.CountAsync(ct);
        int size = Math.Clamp(pageSize, 1, MaximumPageSize);
        int offset = (Math.Clamp(page, 1, 10_000) - 1) * size;
        var rows = await query.OrderByDescending(row => row.PeriodStart).ThenByDescending(row => row.Id)
            .Skip(offset).Take(size).ToArrayAsync(ct);
        return new CourierStatementPage(count, rows.Select(ToSnapshot).ToArray());
    }

    public async Task<CourierStatementSnapshot?> FindAsync(Guid statementId, Guid? scopeCityId, CancellationToken ct)
    {
        var row = await Scoped(scopeCityId).AsNoTracking().SingleOrDefaultAsync(row => row.Id == statementId, ct);
        return row is null ? null : ToSnapshot(row);
    }

    public async Task<Result<CourierStatementSnapshot>> ConfirmPaidAsync(Guid statementId, Guid? scopeCityId, Guid actorUserId,
        DateTimeOffset now, string reason, CancellationToken ct, long threshold = PayoutApproval.DefaultThreshold,
        Guid? validFirstApprover = null, Guid? payoutAccountId = null)
    {
        var row = await Scoped(scopeCityId).SingleOrDefaultAsync(row => row.Id == statementId, ct);
        if (row is null)
        {
            return CommonErrors.NotFound;
        }

        row.UsePayoutAccount(payoutAccountId);
        var confirmed = row.ConfirmPaid(actorUserId, now, reason, threshold, validFirstApprover);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.Entry(row).State = EntityState.Detached;
            var winner = await FindAsync(statementId, scopeCityId, ct);
            return winner is { PaidAt: not null } ? winner : CommonErrors.Conflict;
        }

        return ToSnapshot(row);
    }

    private IQueryable<CourierSettlement> Scoped(Guid? cityId)
        => db.CourierSettlements.Where(row => row.FrozenAt != null && row.CityId != null
            && (cityId == null || row.CityId == cityId));

    private static DateTimeOffset AtStartOfDay(DateOnly date)
    {
        var midnight = date.ToDateTime(TimeOnly.MinValue);
        var boundary = Tehran.IsInvalidTime(midnight) ? midnight.AddHours(1) : midnight;
        return TimeZoneInfo.ConvertTimeToUtc(boundary, Tehran);
    }

    private static CourierStatementSnapshot ToSnapshot(CourierSettlement row)
        => new(row.Id, row.BeneficiaryId, row.IsFleet, row.CityId!.Value, row.PeriodStart, row.PeriodEnd,
            row.Earnings, row.CashCollected, row.Amount, row.DeliveryCount, row.FrozenAt!.Value, row.PaidAt, row.FirstApprovedBy, row.FirstApprovedAt,
            row.PayoutAccountId);
}
