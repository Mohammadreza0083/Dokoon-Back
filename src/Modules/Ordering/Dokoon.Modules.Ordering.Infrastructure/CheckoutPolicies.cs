// TDD skeleton (E8)
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Payments.Contracts;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>Adapts the payment module's availability contract to the checkout policy.</summary>
public sealed class PaymentAvailability(IPaymentMethods methods) : IPaymentAvailability
{
    public Task<bool> AllowsOnlineAsync(Guid restaurantId, CancellationToken ct) => methods.OnlineAvailableAsync(ct);
}

/// <summary>No promo codes until E9: an empty code is "none", any other is visibly rejected.</summary>
public sealed class PromotionPricing : IPromotionPricing
{
    public Task<PromotionQuote> QuoteAsync(string? code, long itemsTotal, CancellationToken ct)
        => Task.FromResult(string.IsNullOrWhiteSpace(code)
            ? new PromotionQuote("none", null, 0)
            : new PromotionQuote("err", "PROMO_INVALID", 0));
}
