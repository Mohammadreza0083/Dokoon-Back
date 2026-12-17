using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.Modules.Ordering.Domain.Pricing;
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Application.Checkout;

/// <summary>The shared result of pricing a draft: what the quote shows and what placement needs.</summary>
public sealed record EvaluatedCart(CheckoutQuote Quote, RestaurantCheckoutSnapshot Restaurant, CustomerAddressSnapshot? Address,
    PromoContext? Promotion = null);

/// <summary>
/// One implementation of the checkout rules for both handlers: restaurant, address, service area,
/// prices, recipient, payment methods and promo. Placement adds its own strict checks on the result.
/// </summary>
public static class CheckoutEvaluation
{
    public static async Task<Result<EvaluatedCart>> EvaluateAsync(Guid userId, CheckoutDraft? draft,
        IRestaurantCatalog catalog, ICustomerAddressQuery addresses, IServiceAreaQuery areas,
        IPaymentAvailability payment, IPromoEvaluator promotions, CancellationToken ct, ICustomerOrderHistory? history = null)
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

        if (!restaurant.Open)
        {
            return OrderingErrors.RestaurantClosed;
        }

        var pickup = draft.Fulfillment == Domain.Orders.Order.Pickup;
        CustomerAddressSnapshot? address = null;
        if (pickup)
        {
            // Pickup needs no address. One may still be sent, but it decides nothing: no ownership
            // error, no zone check and no delivery fee. It is kept only as recipient context.
            if (draft.AddressId != Guid.Empty)
            {
                address = await addresses.GetOwnedAsync(draft.AddressId, userId, ct);
            }
        }
        else
        {
            address = await addresses.GetOwnedAsync(draft.AddressId, userId, ct);
            if (address is null)
            {
                return OrderingErrors.AddressInvalid;
            }

            var city = await areas.CityAtAsync(address.Location, ct);
            if (city != restaurant.CityId || !await catalog.DeliversToAsync(draft.RestaurantId, address.Location, ct))
            {
                return OrderingErrors.OutOfZone;
            }
        }

        var foods = await catalog.FoodsForCheckoutAsync(
            (draft.Lines ?? []).Select(line => line.FoodId).Distinct().ToArray(), ct);
        var menu = foods.Select(food => new MenuItem(food.Id, food.RestaurantId, food.Name, food.Price, food.Available,
            food.Groups.Select(group => new OptionGroup(group.Id, group.Min, group.Max,
                group.Options.Select(option => new MenuOption(option.Id, option.Name, option.PriceDelta, option.Available)).ToArray()))
                .ToArray())).ToArray();
        var draftLines = draft.Lines ?? [];
        var lines = draftLines.Select(line => new DraftLine(line.FoodId, line.Qty, line.OptionIds ?? [])).ToArray();
        // Pickup carries no delivery fee: the customer takes the order from the restaurant.
        var cart = new CartRestaurant(restaurant.Id, restaurant.AllowExtras, pickup ? 0 : restaurant.DeliveryFee);
        var priced = OrderPricer.Price(cart, menu, lines, discount: 0);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        if (!pickup)
        {
            var recipient = Recipient(draft.Recipient, address!);
            if (recipient.IsFailure)
            {
                return recipient.Error;
            }
        }

        var payMethods = new List<string>(2);
        // Paying at the counter is always possible for pickup, even when the restaurant disallows cash delivery.
        if (pickup || restaurant.AllowCash)
        {
            payMethods.Add("cash");
        }

        if (await payment.AllowsOnlineAsync(restaurant.Id, ct))
        {
            payMethods.Add("online");
        }

        PromoContext? context = null;
        var evaluation = new PromoEvaluation("none", null, 0, null);
        if (!string.IsNullOrWhiteSpace(draft.PromoCode))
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

        // Owner decision: there is no minimum order, so the restaurant's value is never enforced.
        return new EvaluatedCart(
            new CheckoutQuote(finalCart, promo, restaurant.EtaMin, restaurant.EtaMax, payMethods, MinOrder: 0, BelowMinBy: 0),
            restaurant, address, context);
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
