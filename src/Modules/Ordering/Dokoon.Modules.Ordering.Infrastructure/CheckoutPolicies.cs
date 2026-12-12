// TDD skeleton (E6)
using Dokoon.Modules.Ordering.Application.Abstractions;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>No online payment until E8; the interface keeps the quote and the contract honest.</summary>
public sealed class PaymentAvailability : IPaymentAvailability
{
    public Task<bool> AllowsOnlineAsync(Guid restaurantId, CancellationToken ct) => Task.FromResult(false);
}

/// <summary>No promo codes until E9: an empty code is "none", any other is visibly rejected.</summary>
public sealed class PromotionPricing : IPromotionPricing
{
    public Task<PromotionQuote> QuoteAsync(string? code, long itemsTotal, CancellationToken ct)
        => Task.FromResult(string.IsNullOrWhiteSpace(code)
            ? new PromotionQuote("none", null, 0)
            : new PromotionQuote("err", "PROMO_INVALID", 0));
}
