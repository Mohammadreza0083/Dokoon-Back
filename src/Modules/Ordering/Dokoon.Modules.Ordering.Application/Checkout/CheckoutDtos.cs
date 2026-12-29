using System.Text.Json.Serialization;
using Dokoon.Modules.Catalog.Contracts;

namespace Dokoon.Modules.Ordering.Application.Checkout;

/// <summary>The customer contract's Quote: the priced cart as the client shows it.</summary>
public sealed record QuoteLineDto(Guid FoodId, string Title, int Qty, long UnitPrice, long Total, bool Available,
    IReadOnlyList<Guid> OptionIds);

public sealed record PromoDto(string Status, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Message);

public sealed record FulfillmentOptionDto(string FulfillmentType, string? DeliveryProvider, bool Available,
    string? UnavailableCode, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? DeliveryFee, long Total, int EtaMin, int EtaMax)
{
    public string? UnavailableMessage => UnavailableCode switch
    {
        "DELIVERY_UNAVAILABLE" => "\u067e\u06cc\u06a9 \u0631\u0633\u062a\u0648\u0631\u0627\u0646 \u0627\u0645\u0631\u0648\u0632 \u062f\u0631 \u062f\u0633\u062a\u0631\u0633 \u0646\u06cc\u0633\u062a",
        "OUT_OF_DELIVERY_RANGE" => "\u062e\u0627\u0631\u062c \u0627\u0632 \u0645\u062d\u062f\u0648\u062f\u0647 \u0627\u0631\u0633\u0627\u0644 \u0627\u06cc\u0646 \u0631\u0633\u062a\u0648\u0631\u0627\u0646",
        _ => null,
    };
}

public sealed record PickupQuoteLocation(double Lat, double Lng);

public sealed record PickupQuoteDto(string Address, PickupQuoteLocation Location, string? RestaurantPhone)
{
    internal static PickupQuoteDto From(RestaurantOrderInfo info)
        => new(info.Address, new PickupQuoteLocation(info.Location.Lat, info.Location.Lng),
            string.IsNullOrWhiteSpace(info.Phone) ? null : info.Phone);
}

public sealed record QuoteDto(IReadOnlyList<QuoteLineDto> Lines, long ItemsTotal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? DeliveryFee, long Discount, long Total,
    long MinOrder, long BelowMinBy, PromoDto Promo, int EtaMin, int EtaMax, IReadOnlyList<string> PayMethods,
    string FulfillmentType, string? DeliveryProvider, IReadOnlyList<FulfillmentOptionDto> FulfillmentOptions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? QuoteId, PickupQuoteDto? Pickup);

public static class CheckoutMapping
{
    public static QuoteDto ToDto(this CheckoutQuote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        return new QuoteDto(
            quote.Cart.Lines.Select(line => new QuoteLineDto(line.FoodId, line.Title, line.Qty, line.UnitPrice, line.Total,
                line.Available, line.OptionIds)).ToArray(),
            quote.Cart.ItemsTotal, quote.DeliveryFeeKnown ? quote.Cart.DeliveryFee : null, quote.Cart.Discount, quote.Cart.Total,
            quote.MinOrder, quote.BelowMinBy, new PromoDto(quote.Promo.Status, quote.Promo.Message),
            quote.EtaMin, quote.EtaMax, quote.PayMethods, quote.FulfillmentType, quote.DeliveryProvider,
            quote.FulfillmentOptions ?? [], quote.QuoteId, quote.Pickup);
    }
}
