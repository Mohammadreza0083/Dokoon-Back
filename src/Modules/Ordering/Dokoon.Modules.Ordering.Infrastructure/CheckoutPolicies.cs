// TDD skeleton (E6)
using Dokoon.Modules.Ordering.Application.Abstractions;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class PaymentAvailability : IPaymentAvailability
{
    public Task<bool> AllowsOnlineAsync(Guid restaurantId, CancellationToken ct) => throw new NotImplementedException();
}

public sealed class PromotionPricing : IPromotionPricing
{
    public Task<PromotionQuote> QuoteAsync(string? code, long itemsTotal, CancellationToken ct)
        => throw new NotImplementedException();
}
