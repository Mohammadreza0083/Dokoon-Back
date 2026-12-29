using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Domain.Pricing;
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Application.Checkout;

/// <summary>The shared result of pricing a draft: what the quote shows and what placement needs.</summary>
public sealed record EvaluatedCart(CheckoutQuote Quote, RestaurantCheckoutSnapshot Restaurant, CustomerAddressSnapshot? Address,
    PromoContext? Promotion = null, bool CashBlockedByDebt = false);

/// <summary>
/// One implementation of the checkout rules for both handlers: restaurant, address, service area,
/// prices, recipient, payment methods and promo. Placement adds its own strict checks on the result.
/// </summary>
public static class CheckoutEvaluation
{
    /// <summary>A guest asks for a price before signing in: no address, no promo and nothing to place an order with.</summary>
    public static bool IsGuest(Guid userId) => userId == Guid.Empty;

    public static async Task<Result<EvaluatedCart>> EvaluateAsync(Guid userId, CheckoutDraft? draft,
        IRestaurantCatalog catalog, ICustomerAddressQuery addresses, IServiceAreaQuery areas,
        IPaymentAvailability payment, IPromoEvaluator promotions, CancellationToken ct, ICustomerOrderHistory? history = null,
        IRestaurantCashDebtGate? debtGate = null, IOrderPausePolicy? pauses = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(addresses);
        ArgumentNullException.ThrowIfNull(areas);
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(promotions);
        if (draft is null)
        {
            return CommonErrors.BadRequest;
        }

        var restaurant = await catalog.GetForCheckoutAsync(draft.RestaurantId, ct);
        if (restaurant is null)
        {
            return CommonErrors.NotFound;
        }

        if (pauses is not null && await pauses.ActiveMessageAsync(restaurant.CityId, ct) is { } pauseMessage)
        {
            return OrderPauseErrors.Paused(pauseMessage);
        }

        if (!restaurant.Open)
        {
            return OrderingErrors.RestaurantClosed;
        }

        var guest = IsGuest(userId);
        var pickup = draft.SelectedFulfillment == Order.Pickup;
        var contractDraft = draft.FulfillmentType is not null || draft.QuoteId is not null;
        CustomerAddressSnapshot? address = null;
        if (!guest && (!pickup || contractDraft && draft.AddressId != Guid.Empty))
        {
            address = await addresses.GetOwnedAsync(draft.AddressId, userId, ct);
            if (!pickup && address is null)
            {
                return OrderingErrors.AddressInvalid;
            }
        }

        restaurant = address is null ? restaurant : restaurant.DeliveringTo(address.Location);
        var unavailableCode = await DeliveryUnavailableAsync(restaurant, address, catalog, areas, ct);
        if (!pickup && !contractDraft && unavailableCode is not null)
        {
            return unavailableCode == "DELIVERY_UNAVAILABLE" ? OrderingErrors.DeliveryUnavailable : OrderingErrors.OutOfZone;
        }

        var foods = await catalog.FoodsForCheckoutAsync(
            (draft.Lines ?? []).Select(line => line.FoodId).Distinct().ToArray(), ct);
        var menu = foods.Select(food => new MenuItem(food.Id, food.RestaurantId, food.Name, food.Price, food.Available,
            food.Groups.Select(group => new OptionGroup(group.Id, group.Min, group.Max,
                group.Options.Select(option => new MenuOption(option.Id, option.Name, option.PriceDelta, option.Available)).ToArray()))
                .ToArray())).ToArray();
        var draftLines = draft.Lines ?? [];
        var lines = draftLines.Select(line => new DraftLine(line.FoodId, line.Qty, line.OptionIds ?? [])).ToArray();
        // The platform courier's fee depends on the distance, so a guest does not see one (owner decision 19).
        var feeKnown = !guest || unavailableCode is not null || restaurant.CourierForDelivery != "loghmechi";
        var deliveryFee = unavailableCode is null && feeKnown ? restaurant.DeliveryFee : 0;
        // Pickup carries no delivery fee: the customer takes the order from the restaurant.
        var cart = new CartRestaurant(restaurant.Id, restaurant.AllowExtras, pickup ? 0 : deliveryFee);
        var priced = OrderPricer.Price(cart, menu, lines, discount: 0);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        if (!guest && !pickup)
        {
            var recipient = Recipient(draft.Recipient, address!);
            if (recipient.IsFailure)
            {
                return recipient.Error;
            }
        }

        var payMethods = new List<string>(2);
        // Pickup can accept cash even if cash delivery is disabled, subject to the account debt cap.
        var cashAllowedByRestaurant = pickup || restaurant.AllowCash;
        var cashBlockedByDebt = cashAllowedByRestaurant && debtGate is not null
            && await debtGate.BlocksCashAsync(restaurant.Id, restaurant.DebtCapOverride, ct);
        if (cashAllowedByRestaurant && !cashBlockedByDebt)
        {
            payMethods.Add("cash");
        }

        if (await payment.AllowsOnlineAsync(restaurant.Id, ct))
        {
            payMethods.Add("online");
        }

        PromoContext? context = null;
        var evaluation = new PromoEvaluation("none", null, 0, null);
        if (guest && !string.IsNullOrWhiteSpace(draft.PromoCode))
        {
            // Not evaluated: codes depend on the customer, and an anonymous answer would let anyone guess them.
            evaluation = new PromoEvaluation("err", "PROMO_SIGN_IN_REQUIRED", 0, null);
        }
        else if (!string.IsNullOrWhiteSpace(draft.PromoCode))
        {
            var hasPriorOrder = history is not null && await history.HasPriorOrderAsync(userId, ct);
            context = new PromoContext(userId, restaurant.Id, restaurant.CityId, priced.Value.ItemsTotal, hasPriorOrder);
            evaluation = await promotions.EvaluateAsync(draft.PromoCode, context, ct);
        }
        var promo = new PromotionQuote(evaluation.Status, evaluation.Reason, evaluation.Discount);
        var finalCart = priced.Value;
        if (promo.Discount > 0)
        {
            var discounted = OrderPricer.Price(cart, menu, lines, promo.Discount);
            if (discounted.IsFailure)
            {
                return discounted.Error;
            }

            finalCart = discounted.Value;
        }

        var courier = OrderFulfillmentText.Provider(restaurant.CourierForDelivery);
        var pickupTotal = finalCart.ItemsTotal - finalCart.Discount;
        FulfillmentOptionDto[] options =
        [
            new("DELIVERY", courier, unavailableCode is null, unavailableCode, feeKnown ? deliveryFee : null, pickupTotal + deliveryFee,
                restaurant.EtaMin, restaurant.EtaMax),
            new("PICKUP", null, true, null, 0, pickupTotal, restaurant.EtaMin, restaurant.EtaMax),
        ];
        // Owner decision: there is no minimum order, so the restaurant's value is never enforced.
        return new EvaluatedCart(
            new CheckoutQuote(finalCart, promo, restaurant.EtaMin, restaurant.EtaMax, payMethods, MinOrder: 0, BelowMinBy: 0,
                pickup ? "PICKUP" : "DELIVERY", pickup ? null : courier, options, DeliveryRadiusKm: restaurant.DeliveryRadiusKm,
                DeliveryFeeKnown: pickup || feeKnown),
            restaurant, pickup ? null : address, context, cashBlockedByDebt);
    }

    private static async Task<string?> DeliveryUnavailableAsync(RestaurantCheckoutSnapshot restaurant, CustomerAddressSnapshot? address,
        IRestaurantCatalog catalog, IServiceAreaQuery areas, CancellationToken ct)
    {
        if (restaurant.CourierForDelivery is null)
        {
            return "DELIVERY_UNAVAILABLE";
        }

        if (address is null)
        {
            return null;
        }

        var city = await areas.CityAtAsync(address.Location, ct);
        if (city != restaurant.CityId)
        {
            return "OUT_OF_DELIVERY_RANGE";
        }

        var withinRadius = restaurant.DeliveryRadiusKm is { } radius
            ? restaurant.Location.DistanceKmTo(address.Location) <= radius
            : await catalog.DeliversToAsync(restaurant.Id, address.Location, ct);
        return withinRadius ? null : "OUT_OF_DELIVERY_RANGE";
    }

    public static Result<(string Name, string Phone, string Mode)> PickupRecipient(RecipientDraft? recipient)
    {
        var name = recipient?.Name?.Trim();
        var phone = PhoneNumber.Create(recipient?.Phone);
        return name is { Length: >= 2 and <= 60 } && phone.IsSuccess
            ? (name, phone.Value.Value, recipient?.Mode == "other" ? "other" : "self")
            : InvalidRecipient;
    }

    /// <summary>self (or absent) copies the address recipient; other asks for a valid name and mobile.</summary>
    public static Result<(string Name, string Phone, string Mode)> Recipient(RecipientDraft? recipient, CustomerAddressSnapshot address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (recipient is null || recipient.Mode == "self")
        {
            return (address.RecipientName, address.RecipientPhone, "self");
        }

        if (recipient.Mode != "other")
        {
            return InvalidRecipient;
        }

        var name = recipient.Name?.Trim();
        var phone = PhoneNumber.Create(recipient.Phone);
        return name is { Length: >= 2 and <= 60 } && phone.IsSuccess
            ? (name, phone.Value.Value, "other")
            : InvalidRecipient;
    }

    public static readonly Error InvalidRecipient = CommonErrors.Validation(
        new Dictionary<string, string[]> { ["recipient"] = ["A recipient name of 2..60 characters and a valid mobile number are required."] });
}
