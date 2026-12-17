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

        if (await failures.IsBlockedAsync(context.CustomerUserId, ct))
        {
            return Invalid();
        }

        var normalized = code.Length <= PromoCode.MaxInputLength ? PromoCode.NormalizeInput(code) : string.Empty;
        var promo = PromoCode.HasValidFormat(normalized)
            ? await db.PromoCodes.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Code == normalized, ct)
            : null;
        if (promo is null)
        {
            await failures.RecordAsync(context.CustomerUserId, ct);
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
        var counts = await db.PromoReservations.Where(r => r.PromoId == promo.Id && r.Status == PromoReservation.Reserved)
            .GroupBy(r => r.PromoId)
            .Select(group => new { Total = group.Count(), Customer = group.Count(r => r.UserId == context.CustomerUserId) })
            .SingleOrDefaultAsync(ct);
        return promo.Evaluate(context, counts?.Total ?? 0, counts?.Customer ?? 0, now);
    }

    private static PromoEvaluation Invalid() => new("err", PromoErrors.Invalid.Code, 0, null);
}
