using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Promotions.Application.Admin;
using Dokoon.Modules.Promotions.Domain.Promos;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Promotions.Infrastructure.Persistence;

public sealed class AdminDiscountCodes(PromotionsDbContext db) : IAdminDiscountCodes
{
    public async Task<(int Total, IReadOnlyList<(PromoCode Code, int Used)> Rows)> ListAsync(AdminCityScope scope,
        Guid? cityFilter, string? search, int skip, int take, CancellationToken ct)
    {
        var promos = Campaigns(scope).AsNoTracking();
        if (cityFilter is { } city)
        {
            promos = promos.Where(promo => promo.CityIds.Contains(city));
        }

        if (!string.IsNullOrEmpty(search))
        {
            promos = promos.Where(promo => promo.Code.Contains(search));
        }

        var total = await promos.CountAsync(ct);
        var rows = await WithUsage(promos.OrderByDescending(promo => promo.StartsAt).ThenByDescending(promo => promo.Id)
            .Skip(skip).Take(take)).ToArrayAsync(ct);
        return (total, rows.Select(row => (row.Promo, row.Used)).ToArray());
    }

    public async Task<(PromoCode Code, int Used)?> FindAsync(Guid id, AdminCityScope scope, CancellationToken ct)
    {
        var found = await WithUsage(Campaigns(scope).Where(promo => promo.Id == id)).SingleOrDefaultAsync(ct);
        return found is null ? null : (found.Promo, found.Used);
    }

    public async Task<bool> TryAddAsync(PromoCode code, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(code);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({8128}, hashtext({code.Code}))", ct);
        if (await db.PromoCodes.AnyAsync(promo => promo.Code == code.Code, ct))
        {
            return false;
        }

        db.PromoCodes.Add(code);
        return true;
    }

    private IQueryable<PromoCode> Campaigns(AdminCityScope scope)
    {
        var query = db.PromoCodes.Where(promo => promo.FundedBy == "platform" && promo.RestaurantIds.Length == 0
            && promo.Kind != "personal_refund" && promo.TotalLimit != null);
        return scope.CityId is { } city
            ? query.Where(promo => promo.CityIds.Length == 1 && promo.CityIds.Contains(city))
            : query;
    }

    private IQueryable<PromoWithUsage> WithUsage(IQueryable<PromoCode> query)
        => query.Select(promo => new PromoWithUsage(promo,
            db.PromoReservations.Count(reservation => reservation.PromoId == promo.Id && reservation.Status == PromoReservation.Consumed)));

    private sealed record PromoWithUsage(PromoCode Promo, int Used);
}
