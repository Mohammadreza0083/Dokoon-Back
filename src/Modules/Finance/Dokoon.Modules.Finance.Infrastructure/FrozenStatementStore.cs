using System.Data;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Domain;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Finance.Infrastructure;

public sealed class FrozenStatementStore(FinanceDbContext db) : IFrozenStatementStore
{
    public Task LockAsync(Guid id, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({8233}, hashtext({id.ToString()}))", ct);

    public async Task<DebtSnapshot> ReadDebtSnapshotAsync(Guid restaurantId, CancellationToken ct)
    {
        // The carry and exclusion set must be read from the same snapshot so a concurrent
        // finalization cannot include the same order in both posted debt and live accrual.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var posted = await FinalizedOrdersAsync(restaurantId, ct);
        var latest = await db.Statements.FromSqlInterpolated($"""
            SELECT DISTINCT ON (city_id) *
            FROM finance.restaurant_statements
            WHERE restaurant_id = {restaurantId}
            ORDER BY city_id, frozen_at DESC, id DESC
            """).AsNoTracking().Where(row => row.Net < 0).ToDictionaryAsync(row => row.CityId, row => -row.Net, ct);
        await transaction.CommitAsync(ct);
        return new DebtSnapshot(posted, latest);
    }

    public async Task<IReadOnlySet<Guid>> FinalizedOrdersAsync(Guid restaurantId, CancellationToken ct)
        => (await db.StatementOrders.Join(db.Statements.Where(statement => statement.RestaurantId == restaurantId),
            order => order.StatementId, statement => statement.Id, (order, _) => order.OrderId).ToArrayAsync(ct)).ToHashSet();

    public async Task<long> OutstandingDebtAsync(Guid restaurantId, Guid cityId, CancellationToken ct)
    {
        var net = await db.Statements.Where(statement => statement.RestaurantId == restaurantId && statement.CityId == cityId)
            .OrderByDescending(statement => statement.FrozenAt).ThenByDescending(statement => statement.Id)
            .Select(statement => (long?)statement.Net).FirstOrDefaultAsync(ct);
        return net is { } amount && amount < 0 ? -amount : 0;
    }

    public void Add(FrozenRestaurantStatement statement, IReadOnlyList<Guid> orderIds)
    {
        ArgumentNullException.ThrowIfNull(statement);
        ArgumentNullException.ThrowIfNull(orderIds);
        db.Statements.Add(statement);
        db.StatementOrders.AddRange(orderIds.Select(id => new StatementOrder(id, statement.Id)));
    }

    public async Task<IReadOnlyList<FrozenRestaurantStatement>> ListForRestaurantAsync(Guid restaurantId, int take, CancellationToken ct)
        => await db.Statements.AsNoTracking().Where(statement => statement.RestaurantId == restaurantId)
            .OrderByDescending(statement => statement.FrozenAt).ThenByDescending(statement => statement.Id).Take(take).ToArrayAsync(ct);

    public Task<FrozenRestaurantStatement?> FindForRestaurantAsync(Guid restaurantId, Guid id, CancellationToken ct)
        => db.Statements.AsNoTracking().SingleOrDefaultAsync(statement => statement.RestaurantId == restaurantId && statement.Id == id, ct);

    public Task<FrozenRestaurantStatement?> FindAsync(Guid id, Guid? cityId, CancellationToken ct)
        => Scope(cityId).SingleOrDefaultAsync(statement => statement.Id == id, ct);

    public async Task<(int Total, IReadOnlyList<FrozenRestaurantStatement> Items)> ListAsync(Guid? cityId, string? status,
        string? search, int skip, int take, CancellationToken ct)
    {
        var rows = Scope(cityId).AsNoTracking();
        rows = status switch
        {
            "PAID" => rows.Where(statement => statement.PaidAt != null),
            "DEBTOR" => rows.Where(statement => statement.Net < 0),
            "PENDING" => rows.Where(statement => statement.PaidAt == null && statement.Net >= 0),
            _ => rows,
        };
        if (!string.IsNullOrEmpty(search))
        {
            var escaped = search.Replace("!", "!!", StringComparison.Ordinal).Replace("%", "!%", StringComparison.Ordinal)
                .Replace("_", "!_", StringComparison.Ordinal);
            var pattern = $"%{escaped}%";
            rows = rows.Where(statement => EF.Functions.ILike(statement.Name, pattern, "!"));
        }

        var total = await rows.CountAsync(ct);
        var page = await rows.OrderByDescending(statement => statement.FrozenAt).ThenByDescending(statement => statement.Id)
            .Skip(skip).Take(take).ToArrayAsync(ct);
        return (total, page);
    }

    public async Task<(int Total, IReadOnlyList<FrozenRestaurantStatement> Items)> ListDebtsAsync(Guid? cityId,
        string? search, DebtLevelFilter? level, int skip, int take, CancellationToken ct)
    {
        // The newest statement replaces that restaurant/city account's previous carry. Older
        // negative statements are retained for audit and must not be summed again.
        var restaurants = level?.CapOverrides.Keys.ToArray() ?? [];
        var caps = level?.CapOverrides.Values.ToArray() ?? [];
        var current = db.Statements.FromSqlInterpolated($"""
            SELECT account.*
            FROM (
                SELECT DISTINCT ON (restaurant_id, city_id) *
                FROM finance.restaurant_statements
                WHERE ({cityId}::uuid IS NULL OR city_id = {cityId})
                ORDER BY restaurant_id, city_id, frozen_at DESC, id DESC
            ) AS account
            LEFT JOIN unnest({restaurants}::uuid[], {caps}::bigint[]) AS own(restaurant_id, cap)
                ON own.restaurant_id = account.restaurant_id
            WHERE {level?.Level}::text IS NULL OR {level?.Level}::text = CASE
                WHEN -account.net >= COALESCE(own.cap, {level?.DefaultCap}::bigint) THEN 'capped'
                WHEN -account.net * 100::numeric >= COALESCE(own.cap, {level?.DefaultCap}::bigint) * {level?.WarnPercent}::numeric THEN 'warn'
                ELSE 'ok' END
            """).AsNoTracking().Where(statement => statement.Net < 0);
        if (!string.IsNullOrEmpty(search))
        {
            var escaped = search.Replace("!", "!!", StringComparison.Ordinal).Replace("%", "!%", StringComparison.Ordinal)
                .Replace("_", "!_", StringComparison.Ordinal);
            var pattern = $"%{escaped}%";
            current = current.Where(statement => EF.Functions.ILike(statement.Name, pattern, "!"));
        }

        var total = await current.CountAsync(ct);
        var page = await current.OrderBy(statement => statement.Net).ThenBy(statement => statement.Id)
            .Skip(skip).Take(take).ToArrayAsync(ct);
        return (total, page);
    }

    private IQueryable<FrozenRestaurantStatement> Scope(Guid? cityId)
        => db.Statements.Where(statement => cityId == null || statement.CityId == cityId);
}
