using Dokoon.Modules.Promotions.Contracts;
using Dokoon.Modules.Promotions.Domain;
using Dokoon.Modules.Promotions.Domain.Promos;
using Dokoon.Modules.Promotions.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class PromoReservations(PromotionsDbContext db, TimeProvider clock) : IPromoReservations
{
    public async Task<Result<PromoEvaluation>> ReserveAsync(string code, Guid orderId, PromoContext context, CancellationToken ct)
    {
        var normalized = code.Length <= PromoCode.MaxInputLength ? PromoCode.NormalizeInput(code) : string.Empty;
        if (!PromoCode.HasValidFormat(normalized))
        {
            return PromoErrors.NotReservable;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var customerKey = $"promotions:reserve:{context.CustomerUserId:N}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({customerKey}, 0))", ct);
        var principals = await db.PromoCodes
            .FromSqlInterpolated($"SELECT * FROM promotions.promo_codes WHERE code = {normalized} FOR UPDATE")
            .AsNoTracking().ToListAsync(ct);
        var promo = principals.SingleOrDefault();
        if (promo is null)
        {
            return PromoErrors.NotReservable;
        }

        var existing = await db.PromoReservations.AsNoTracking().SingleOrDefaultAsync(r => r.OrderId == orderId, ct);
        if (existing is not null)
        {
            return existing.PromoId == promo.Id && existing.UserId == context.CustomerUserId
                && existing.Status is PromoReservation.Reserved or PromoReservation.Consumed
                ? Applied(promo, existing.Discount)
                : PromoErrors.NotReservable;
        }

        var now = clock.GetUtcNow();
        var result = await PromoEvaluator.EligibilityAsync(db, promo, context, now, ct);
        if (result.IsFailure || context.ExpectedDiscount is { } expected && result.Value != expected)
        {
            return PromoErrors.NotReservable;
        }

        var reservation = PromoReservation.Create(promo.Id, context.CustomerUserId, orderId, result.Value, now);
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO promotions.promo_reservations (id, promo_id, user_id, order_id, discount, status, created_at)
            VALUES ({reservation.Id}, {reservation.PromoId}, {reservation.UserId}, {reservation.OrderId},
                    {reservation.Discount}, {reservation.Status}, {reservation.CreatedAt})
            ON CONFLICT (order_id) DO NOTHING
            """, ct);
        if (inserted == 0)
        {
            return PromoErrors.NotReservable;
        }

        await transaction.CommitAsync(ct);
        return Applied(promo, result.Value);
    }

    private static PromoEvaluation Applied(PromoCode promo, long discount)
        => new("ok", null, discount, promo.Id, promo.Code);
}
