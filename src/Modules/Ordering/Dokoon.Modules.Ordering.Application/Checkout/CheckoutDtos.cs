using System.Text.Json.Serialization;

namespace Dokoon.Modules.Ordering.Application.Checkout;

/// <summary>The customer contract's Quote: the priced cart as the client shows it.</summary>
public sealed record QuoteLineDto(Guid FoodId, string Title, int Qty, long UnitPrice, long Total, bool Available,
    IReadOnlyList<Guid> OptionIds);

public sealed record PromoDto(string Status, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Message);

public sealed record QuoteDto(IReadOnlyList<QuoteLineDto> Lines, long ItemsTotal, long DeliveryFee, long Discount, long Total,
    long MinOrder, long BelowMinBy, PromoDto Promo, int EtaMin, int EtaMax, IReadOnlyList<string> PayMethods);

public static class CheckoutMapping
{
    public static QuoteDto ToDto(this CheckoutQuote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        return new QuoteDto(
            quote.Cart.Lines.Select(line => new QuoteLineDto(line.FoodId, line.Title, line.Qty, line.UnitPrice, line.Total,
                line.Available, line.OptionIds)).ToArray(),
            quote.Cart.ItemsTotal, quote.Cart.DeliveryFee, quote.Cart.Discount, quote.Cart.Total,
            quote.MinOrder, quote.BelowMinBy, new PromoDto(quote.Promo.Status, quote.Promo.Message),
            quote.EtaMin, quote.EtaMax, quote.PayMethods);
    }
}
