using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Domain;

/// <summary>Business failures of the ordering module; codes are the contract's error codes.</summary>
public static class OrderingErrors
{
    public static readonly Error RestaurantClosed = new("RESTAURANT_CLOSED", "The restaurant is closed right now.", ErrorKind.Conflict);
    public static readonly Error ItemUnavailable = new("ITEM_UNAVAILABLE", "An item is no longer available.", ErrorKind.Conflict);
    public static readonly Error AddressInvalid = new("ADDRESS_INVALID", "The address is invalid.", ErrorKind.Validation);
    public static readonly Error DeliveryUnavailable = new("DELIVERY_UNAVAILABLE", "Delivery is unavailable for this restaurant.", ErrorKind.Validation);
    public static readonly Error OutOfDeliveryRange = new("OUT_OF_DELIVERY_RANGE", "The address is outside the restaurant's delivery range.", ErrorKind.Validation);
    public static readonly Error InvalidTransition = new("INVALID_TRANSITION", "The order is not in a state that allows this.", ErrorKind.Conflict);
    public static readonly Error QuoteExpired = new("QUOTE_EXPIRED", "The quote is no longer valid. Request another quote.", ErrorKind.Conflict);
    public static readonly Error PartnerTermsUnavailable = new("PARTNER_TERMS_UNAVAILABLE", "Partner terms are not available.", ErrorKind.ServiceUnavailable);
    public static readonly Error CheckoutQuoteUnavailable = new("CHECKOUT_QUOTE_UNAVAILABLE", "The quote could not be saved. Try again.", ErrorKind.ServiceUnavailable);
    public static readonly Error OutOfZone = new("OUT_OF_ZONE", "The address is outside the restaurant's delivery zone.", ErrorKind.Validation);
    public static readonly Error PaymentNotApplicable = new("PAYMENT_NOT_APPLICABLE", "The payment cannot be applied to this order.", ErrorKind.Conflict);
    public static readonly Error OrderNotPayable = new("ORDER_NOT_PAYABLE", "The order cannot be paid in its current state.", ErrorKind.Conflict);
    public static readonly Error CashNotAllowed = new("CASH_NOT_ALLOWED", "Cash payment is not available.", ErrorKind.Validation);
    public static readonly Error PayMethodUnavailable = new("PAY_METHOD_UNAVAILABLE", "The payment method is not available.", ErrorKind.Validation);
    public static readonly Error CancelNotAllowed = new("CANCEL_NOT_ALLOWED", "The order can no longer be canceled.", ErrorKind.Conflict);
    public static readonly Error AlreadyAnswered = new("ALREADY_ANSWERED", "The order was already answered.", ErrorKind.Conflict);
    public static readonly Error OrderExpired = new("ORDER_EXPIRED", "The accept deadline has passed.", ErrorKind.Conflict);
    public static readonly Error OrderStateConflict = new("ORDER_STATE_CONFLICT", "The order is not in a state that allows this.", ErrorKind.Conflict);
    public static readonly Error PrepTooLong = new("PREP_TOO_LONG", "The total preparation time would exceed the limit.", ErrorKind.Validation);
    // TDD skeleton (E7)
    public static readonly Error CourierNotAssigned = new("COURIER_NOT_ASSIGNED", "No courier is assigned.", ErrorKind.Conflict);
    public static readonly Error OrderNotDelivered = new("ORDER_NOT_DELIVERED", "Only a delivered order can be rated.", ErrorKind.Conflict);
    public static readonly Error AlreadyRated = new("ALREADY_RATED", "This order was already rated.", ErrorKind.Conflict);
    public static readonly Error ReportLimit = new("REPORT_LIMIT", "This order has reached its report limit.", ErrorKind.Conflict);
    public static readonly Error UploadNotFound = new("UPLOAD_NOT_FOUND", "An attached upload was not found.", ErrorKind.Validation);

    public static Error OptionInvalid(Guid? groupId = null)
        => new("OPTION_INVALID", "An option selection is invalid.", ErrorKind.Validation)
        {
            Details = groupId is { } id ? new Dictionary<string, object?> { ["groupId"] = id } : null,
        };

    public static Error ItemUnavailableFor(IEnumerable<Guid> foodIds)
        => new("ITEM_UNAVAILABLE", "An item is no longer available.", ErrorKind.Conflict)
        {
            Details = new Dictionary<string, object?> { ["foodIds"] = foodIds.ToArray() },
        };

    public static Error PriceChanged(IReadOnlyList<(Guid FoodId, long UnitPrice)> lines)
        => new("PRICE_CHANGED", "A price changed since the quote; re-quote and confirm.", ErrorKind.Conflict)
        {
            Details = new Dictionary<string, object?>
            {
                ["lines"] = lines.Select(line => new { foodId = line.FoodId, unitPrice = line.UnitPrice }).ToArray(),
            },
        };
}
