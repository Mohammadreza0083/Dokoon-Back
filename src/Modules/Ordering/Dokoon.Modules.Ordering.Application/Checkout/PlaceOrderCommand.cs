using Dokoon.BuildingBlocks.Application;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Application.CustomerOrders;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.Checkout;

public sealed record PlacedOrder(Guid Id, string Number, string Status, int Step, long Discount, long Total,
    DateTimeOffset PlacedAt, DateTimeOffset AcceptDeadline, long ItemsTotal = 0, long DeliveryFee = 0,
    string PayMethod = Order.Cash, string PaymentStatus = Order.CashDue, int EtaMin = 0, int EtaMax = 0,
    string? Fulfillment = null, string? CourierMode = null, PaymentInitDto? Payment = null);

public sealed record EvaluatedCheckout(CheckoutQuote Quote, RestaurantCheckoutSnapshot Restaurant,
    RestaurantOrderInfo RestaurantDetails, CustomerAddressSnapshot? Address, PromoContext? Promotion = null);

public interface IOrderCheckoutEvaluator
{
    Task<Result<EvaluatedCheckout>> EvaluateAsync(Guid userId, CheckoutDraft draft, CancellationToken ct);
}

public interface IOrderPlacementWriter
{
    Task<IAsyncDisposable> LockCustomerAsync(Guid customerId, CancellationToken ct);

    Task<string> NextNumberAsync(CancellationToken ct);

    Task<Guid> AddAsync(OrderPlacement placement, CancellationToken ct);

    /// <summary>Commits the staged order before the payment gateway is called (slow external work).</summary>
    Task SaveAsync(CancellationToken ct);
}

public sealed record PlaceOrderCommand(Guid UserId, CheckoutDraft Draft)
    : ICommand<Result<PlacedOrder>>, INonTransactionalCommand;

public sealed class PlaceOrderCommandValidator : AbstractValidator<PlaceOrderCommand>
{
    public PlaceOrderCommandValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();
        RuleFor(command => command.Draft).NotNull();
        When(command => command.Draft is not null, () =>
        {
            RuleFor(command => command.Draft.RestaurantId).NotEmpty();
            RuleFor(command => command.Draft.SelectedFulfillment).Must(fulfillment => fulfillment is Order.Delivery or Order.Pickup)
                .WithMessage("fulfillment must be delivery or pickup.");
            RuleFor(command => command.Draft.FulfillmentType).Must(type => type is null or "DELIVERY" or "PICKUP");
            RuleFor(command => command.Draft.QuoteId).MaximumLength(64);
            RuleFor(command => command.Draft.Recipient).Must(recipient => CheckoutEvaluation.PickupRecipient(recipient).IsSuccess)
                .When(command => command.Draft.FulfillmentType == "PICKUP")
                .WithMessage("A pickup recipient needs a name and a valid mobile number.");
            RuleFor(command => command.Draft.AddressId).NotEmpty()
                .When(command => command.Draft.SelectedFulfillment != Order.Pickup)
                .WithMessage("addressId is required for delivery.");
            RuleFor(command => command.Draft.Lines)
                .Must(lines => lines is { Count: >= 1 and <= QuoteCheckoutQueryValidator.MaxLines });
            RuleForEach(command => command.Draft.Lines).ChildRules(line =>
            {
                line.RuleFor(l => l.FoodId).NotEmpty();
                line.RuleFor(l => l.Qty).InclusiveBetween(1, QuoteCheckoutQueryValidator.MaxQuantity);
            });
            RuleFor(command => command.Draft.PayMethod).Must(method => method is "cash" or "online");
            RuleFor(command => command.Draft.Note).MaximumLength(QuoteCheckoutQueryValidator.MaxNoteLength);
            RuleFor(command => command.Draft.Recipient).Must(recipient =>
                    recipient is null || recipient.Mode is not "other" || recipient.Name is { Length: <= 60 })
                .When(command => command.Draft.SelectedFulfillment != Order.Pickup)
                .WithMessage("The recipient name is too long.");
        });
    }
}

public sealed class PlaceOrderHandler(IOrderCheckoutEvaluator checkout, IOrderPlacementWriter orders,
    IAcceptDeadlinePolicy deadlinePolicy, TimeProvider clock, ICustomerContactQuery customerContacts, ICustomerOrderAccess orderAccess,
    IPaymentInitiator? payments = null, IPromoReservations? promoReservations = null,
    IPromoQuoteState? promoQuotes = null, ICustomerOrderHistory? history = null, ICheckoutQuoteStore? checkoutQuotes = null,
    IOrderPausePolicy? pauses = null)
    : ICommandHandler<PlaceOrderCommand, Result<PlacedOrder>>
{
    public async ValueTask<Result<PlacedOrder>> Handle(PlaceOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var evaluated = await checkout.EvaluateAsync(command.UserId, command.Draft, cancellationToken);
        if (evaluated.IsFailure)
        {
            return evaluated.Error;
        }

        var value = evaluated.Value;
        var quote = value.Quote;
        if (command.Draft.QuoteId is { } quoteId)
        {
            if (checkoutQuotes is null)
            {
                return OrderingErrors.CheckoutQuoteUnavailable;
            }

            var confirmed = await checkoutQuotes.FindAsync(command.UserId, quoteId, cancellationToken);
            if (confirmed != CheckoutQuoteVersion.From(command.Draft, quote))
            {
                if (command.Draft.SelectedFulfillment == Order.Pickup)
                {
                    quote = quote with { Pickup = PickupQuoteDto.From(value.RestaurantDetails) };
                }

                var replacement = await checkoutQuotes.IssueAsync(command.UserId, command.Draft, quote, cancellationToken);
                return replacement.IsFailure
                    ? replacement.Error
                    : new Error("FULFILLMENT_CHANGED", "The fulfillment quote changed. Review it and confirm again.", ErrorKind.Conflict)
                    {
                        Details = new Dictionary<string, object?> { ["quote"] = replacement.Value.ToDto() },
                    };
            }
        }

        if (quote.SelectedOption is { Available: false } unavailableOption)
        {
            return unavailableOption.UnavailableCode == "DELIVERY_UNAVAILABLE"
                ? OrderingErrors.DeliveryUnavailable : OrderingErrors.OutOfDeliveryRange;
        }

        // Stricter than the quote: the customer must have seen these numbers before placing.
        var unavailable = quote.Cart.Lines.Where(line => !line.Available).Select(line => line.FoodId).ToArray();
        if (unavailable.Length > 0)
        {
            return OrderingErrors.ItemUnavailableFor(unavailable);
        }

        var changed = (command.Draft.Lines ?? [])
            .Select((line, index) => (line, index))
            .Where(pair => pair.line.ClientUnitPrice is { } price && price != quote.Cart.Lines[pair.index].UnitPrice)
            .Select(pair => (pair.line.FoodId, quote.Cart.Lines[pair.index].UnitPrice))
            .ToArray();
        if (changed.Length > 0)
        {
            return OrderingErrors.PriceChanged(changed);
        }

        if (!quote.PayMethods.Contains(command.Draft.PayMethod))
        {
            return OrderingErrors.PayMethodUnavailable;
        }

        var recipient = command.Draft.SelectedFulfillment == Order.Pickup
            ? await ResolvePickupRecipientAsync(command.Draft, command.UserId, cancellationToken)
            : CheckoutEvaluation.Recipient(command.Draft.Recipient, value.Address!);
        if (recipient.IsFailure)
        {
            return recipient.Error;
        }

        // Serialize placements through the order commit so a competing placement can see the new order.
        await using var customerLock = await orders.LockCustomerAsync(command.UserId, cancellationToken);
        if (pauses is not null && await pauses.ActiveMessageForPlacementAsync(value.Restaurant.CityId, cancellationToken) is { } pauseMessage)
        {
            return OrderPauseErrors.Paused(pauseMessage);
        }
        if (!await orderAccess.CanPlaceOrderAsync(command.UserId, cancellationToken))
        {
            return new Error("CUSTOMER_BLOCKED", "This customer cannot place orders.", ErrorKind.Forbidden);
        }

        var orderId = Ids.New();
        var code = command.Draft.PromoCode;
        PromoEvaluation? reservedPromo = null;
        if (!string.IsNullOrWhiteSpace(code))
        {
            var expectedDiscount = quote.Promo.Status == "ok" ? (long?)quote.Promo.Discount : null;
            if (promoQuotes is not null && await promoQuotes.HasDiscountChangedAsync(command.UserId, value.Restaurant.Id,
                code, expectedDiscount, cancellationToken))
            {
                return OrderingErrors.PriceChanged([]);
            }

            if (expectedDiscount is not null)
            {
                if (promoReservations is null || value.Promotion is not { } context)
                {
                    return OrderingErrors.PriceChanged([]);
                }

                var hasPriorOrder = history is null
                    ? context.HasPriorOrder
                    : await history.HasPriorOrderAsync(command.UserId, cancellationToken);
                var reserved = await promoReservations.ReserveAsync(code, orderId,
                    context with { HasPriorOrder = hasPriorOrder, ExpectedDiscount = expectedDiscount }, cancellationToken);
                if (reserved.IsFailure || reserved.Value.Discount != expectedDiscount)
                {
                    return OrderingErrors.PriceChanged([]);
                }

                reservedPromo = reserved.Value;
            }
        }

        var now = clock.GetUtcNow();
        var deadline = now.AddSeconds(deadlinePolicy.AcceptTimeoutSec);
        var online = command.Draft.PayMethod == Order.Online;
        var paymentDeadline = online ? now.AddSeconds(deadlinePolicy.PaymentTimeoutSec) : (DateTimeOffset?)null;
        var number = await orders.NextNumberAsync(cancellationToken);
        var address = value.Address;
        // Pickup has no delivery address, but the order row keeps non-null address columns: a
        // placeholder anchored at the restaurant is stored and hidden from the customer DTO.
        var orderAddress = address is null
            ? new OrderAddress(Guid.Empty, "Pickup", "Pickup", null, null, value.Restaurant.Location, value.Restaurant.CityId)
            : new OrderAddress(address.Id, address.Title, address.FullText, address.Plaque, address.Unit, address.Location, value.Restaurant.CityId);
        var courierMode = command.Draft.SelectedFulfillment == Order.Pickup ? null : value.Restaurant.CourierForDelivery;
        var placement = new OrderPlacement(number, command.UserId, value.Restaurant.Id, value.RestaurantDetails.Name,
            value.Restaurant.Location, value.Restaurant.CommissionPercent,
            orderAddress,
            recipient.Value.Name, recipient.Value.Phone, recipient.Value.Mode,
            quote.Cart.Lines.Select(line => new OrderLine(line.FoodId, line.Title, line.Qty, line.UnitPrice, line.Total,
                (line.Options ?? []).Select(option => new OrderOption(option.Id, option.Title, option.PriceDelta)).ToArray())).ToArray(),
            quote.Cart.ItemsTotal, quote.Cart.DeliveryFee, quote.Cart.Discount, quote.Cart.Total,
            value.Restaurant.EtaMin, value.Restaurant.EtaMax, command.Draft.Note, now, deadline, command.Draft.PayMethod,
            Fulfillment: command.Draft.SelectedFulfillment, PaymentDeadline: paymentDeadline,
            PromoId: reservedPromo?.PromoId, PromoCode: reservedPromo?.NormalizedCode, OrderId: orderId, CourierMode: courierMode);
        var id = await orders.AddAsync(placement, cancellationToken);
        await orders.SaveAsync(cancellationToken);
        if (!online)
        {
            return new PlacedOrder(id, number, OrderStatus.Placed.ToContract(), 0, quote.Cart.Discount, quote.Cart.Total,
                now, deadline, quote.Cart.ItemsTotal, quote.Cart.DeliveryFee, Order.Cash, Order.CashDue,
                value.Restaurant.EtaMin, value.Restaurant.EtaMax, command.Draft.SelectedFulfillment, courierMode);
        }

        // The initiator is best effort: a gateway failure still answers 201 and the client retries.
        PaymentInitDto? payment = null;
        if (payments is not null)
        {
            var started = await payments.StartAsync(new PaymentStartRequest(id, command.UserId, quote.Cart.Total,
                paymentDeadline!.Value, recipient.Value.Phone), cancellationToken);
            if (started.IsSuccess)
            {
                payment = new PaymentInitDto(started.Value.Provider, started.Value.RedirectUrl, started.Value.ExpiresAt);
            }
        }

        return new PlacedOrder(id, number, OrderStatus.PendingPayment.ToContract(), 0, quote.Cart.Discount,
            quote.Cart.Total, now, deadline, quote.Cart.ItemsTotal, quote.Cart.DeliveryFee, Order.Online, "pending",
            value.Restaurant.EtaMin, value.Restaurant.EtaMax, command.Draft.SelectedFulfillment, courierMode, Payment: payment);
    }

    private async Task<Result<(string Name, string Phone, string Mode)>> ResolvePickupRecipientAsync(CheckoutDraft draft, Guid userId, CancellationToken ct)
    {
        if (draft.FulfillmentType is not null)
        {
            return CheckoutEvaluation.PickupRecipient(draft.Recipient);
        }

        var contact = await customerContacts.GetAsync(userId, ct);
        return contact.IsSuccess
            ? (contact.Value.Name ?? string.Empty, contact.Value.Phone, "self")
            : contact.Error;
    }
}
