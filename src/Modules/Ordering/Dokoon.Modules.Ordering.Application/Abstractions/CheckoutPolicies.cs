// TDD skeleton (E6)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Application.Abstractions;

public interface IPaymentAvailability
{
    Task<bool> AllowsOnlineAsync(Guid restaurantId, CancellationToken ct);
}

public interface IPromotionPricing
{
    Task<PromotionQuote> QuoteAsync(string? code, long itemsTotal, CancellationToken ct);
}

public sealed record PromotionQuote(string Status, string? Message, long Discount);

public interface IAcceptDeadlinePolicy
{
    int AcceptTimeoutSec { get; }

    /// <summary>How long an online order may wait for its payment before it expires.</summary>
    int PaymentTimeoutSec { get; }
}

public interface IRouteEstimator
{
    int EstimateMinutes(GeoPoint from, GeoPoint to);
}
