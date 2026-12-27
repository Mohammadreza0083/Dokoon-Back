using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Application.Checkout;

public sealed record CheckoutQuoteVersion(Guid RestaurantId, Guid? AddressId, string FulfillmentType,
    string? DeliveryProvider, bool Available, long DeliveryFee, double? DeliveryRadiusKm)
{
    public static CheckoutQuoteVersion From(CheckoutDraft draft, CheckoutQuote quote)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(quote);
        var pickup = draft.SelectedFulfillment == Order.Pickup;
        return new CheckoutQuoteVersion(draft.RestaurantId, pickup ? null : draft.AddressId,
            quote.FulfillmentType, quote.DeliveryProvider, quote.SelectedOption?.Available ?? true, quote.Cart.DeliveryFee,
            pickup ? null : quote.DeliveryRadiusKm);
    }
}

public interface ICheckoutQuoteStore
{
    Task<CheckoutQuoteVersion?> FindAsync(Guid userId, string quoteId, CancellationToken ct);
    Task<Result<CheckoutQuote>> IssueAsync(Guid userId, CheckoutDraft draft, CheckoutQuote quote, CancellationToken ct);
}
