using Dokoon.Modules.Promotions.Contracts;
using Dokoon.Modules.Promotions.Domain;
using Dokoon.Modules.Promotions.Domain.Promos;
using Dokoon.Modules.Promotions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class PromoEvaluator(PromotionsDbContext db, FailedLookupCounter failures, TimeProvider clock) : IPromoEvaluator
{
    public async Task<PromoEvaluation> EvaluateAsync(string? code, PromoContext context, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return new PromoEvaluation("none", null, 0, null);
        }

        var attempt = await failures.TryAcquireAsync(context.CustomerUserId, ct);
        if (attempt is null)
        {
            return Invalid();
        }

        var normalized = code.Length <= PromoCode.MaxInputLength ? PromoCode.NormalizeInput(code) : string.Empty;
        var promo = PromoCode.HasValidFormat(normalized)
            ? await db.PromoCodes.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Code == normalized, ct)
            : null;
        if (promo is not { Active: true } || !await failures.ReturnAsync(context.CustomerUserId, attempt, ct))
        {
            return Invalid();
        }

        var result = await EligibilityAsync(db, promo, context, clock.GetUtcNow(), ct);
        return result.IsSuccess
            ? new PromoEvaluation("ok", null, result.Value, promo.Id, promo.Code)
            : new PromoEvaluation("err", result.Error.Code, 0, null);
    }

    internal static async Task<Dokoon.SharedKernel.Result<long>> EligibilityAsync(PromotionsDbContext db, PromoCode promo,
        PromoContext context, DateTimeOffset now, CancellationToken ct)
    {
        // A pending payment is outside order history but already holds a first-order discount.
        if (promo.FirstOrderOnly && !context.HasPriorOrder)
        {
            var hasFirstOrderReservation = await (
                from reservation in db.PromoReservations
                join reservedPromo in db.PromoCodes on reservation.PromoId equals reservedPromo.Id
                where reservation.UserId == context.CustomerUserId && reservation.Status == PromoReservation.Reserved
                    && reservedPromo.FirstOrderOnly
                select reservation.Id).AnyAsync(ct);
            context = context with { HasPriorOrder = hasFirstOrderReservation };
        }

        var counts = await db.PromoReservations.Where(r => r.PromoId == promo.Id
            && (r.Status == PromoReservation.Reserved || r.Status == PromoReservation.Consumed))
            .GroupBy(r => r.PromoId)
            .Select(group => new { Total = group.Count(), Customer = group.Count(r => r.UserId == context.CustomerUserId) })
            .SingleOrDefaultAsync(ct);
        return promo.Evaluate(context, counts?.Total ?? 0, counts?.Customer ?? 0, now);
    }

    private static PromoEvaluation Invalid() => new("err", PromoErrors.Invalid.Code, 0, null);
}
