using Dokoon.Modules.Promotions.Contracts;
using Dokoon.Modules.Promotions.Domain;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class DisabledPromoEvaluator : IPromoEvaluator
{
    public Task<PromoEvaluation> EvaluateAsync(string? code, PromoContext context, CancellationToken ct)
        => Task.FromResult(string.IsNullOrWhiteSpace(code)
            ? new PromoEvaluation("none", null, 0, null)
            : new PromoEvaluation("err", "PROMO_INVALID", 0, null));
}

public sealed class UnavailablePromoReservations : IPromoReservations
{
    public Task<Result<PromoEvaluation>> ReserveAsync(string code, Guid orderId, PromoContext context, CancellationToken ct)
        => Task.FromResult<Result<PromoEvaluation>>(PromoErrors.NotReservable);
}
