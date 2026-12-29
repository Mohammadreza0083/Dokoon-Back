using System.Text.Json.Serialization;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Pricing;
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.Checkout;

public sealed record CheckoutLine(Guid FoodId, int Qty, IReadOnlyList<Guid> OptionIds, long? ClientUnitPrice = null);
public sealed record RecipientDraft(string Mode, string? Name = null, string? Phone = null);
public sealed record CheckoutDraft(Guid RestaurantId, Guid AddressId, IReadOnlyList<CheckoutLine> Lines,
    string PayMethod, RecipientDraft? Recipient = null, string? Note = null, string? PromoCode = null,
    string Fulfillment = Domain.Orders.Order.Delivery, string? FulfillmentType = null, string? QuoteId = null)
{
    [JsonIgnore]
    public string SelectedFulfillment => FulfillmentType?.ToLowerInvariant() ?? Fulfillment;
}
public sealed record CheckoutQuote(PricedCart Cart, PromotionQuote Promo, int EtaMin, int EtaMax,
    IReadOnlyList<string> PayMethods, long MinOrder, long BelowMinBy, string FulfillmentType = "DELIVERY",
    string? DeliveryProvider = null, IReadOnlyList<FulfillmentOptionDto>? FulfillmentOptions = null, string? QuoteId = null,
    PickupQuoteDto? Pickup = null, double? DeliveryRadiusKm = null, bool DeliveryFeeKnown = true)
{
    public FulfillmentOptionDto? SelectedOption => FulfillmentOptions?.Single(option => option.FulfillmentType == FulfillmentType);

    public CheckoutQuote WithoutPromo()
    {
        var discount = Cart.Discount;
        return this with
        {
            Cart = Cart with { Discount = 0, Total = Cart.Total + discount },
            Promo = new PromotionQuote("err", "PROMO_INVALID", 0),
            FulfillmentOptions = FulfillmentOptions?.Select(option => option with { Total = option.Total + discount }).ToArray(),
        };
    }
}

/// <summary>Prices a cart. An empty <paramref name="UserId"/> is a guest (see <see cref="CheckoutEvaluation.IsGuest"/>).</summary>
public sealed record QuoteCheckoutQuery(Guid UserId, CheckoutDraft Draft) : IQuery<Result<CheckoutQuote>>;

public sealed class QuoteCheckoutQueryValidator : AbstractValidator<QuoteCheckoutQuery>
{
    public const int MaxNoteLength = 300;
    public const int MaxGuestLines = 100;

    public QuoteCheckoutQueryValidator()
    {
        RuleFor(query => query.Draft).NotNull();
        When(query => query.Draft is not null, () =>
        {
            RuleFor(query => query.Draft.RestaurantId).NotEmpty();
            RuleFor(query => query.Draft.SelectedFulfillment).Must(fulfillment => fulfillment is Domain.Orders.Order.Delivery or Domain.Orders.Order.Pickup)
                .WithMessage("fulfillment must be delivery or pickup.");
            RuleFor(query => query.Draft.FulfillmentType).Must(type => type is null or "DELIVERY" or "PICKUP");
            RuleFor(query => query.Draft.QuoteId).MaximumLength(64);
            RuleFor(query => query.Draft.Recipient).Must(recipient => CheckoutEvaluation.PickupRecipient(recipient).IsSuccess)
                .When(query => query.Draft.FulfillmentType == "PICKUP")
                .WithMessage("A pickup recipient needs a name and a valid mobile number.");
            RuleFor(query => query.Draft.AddressId).NotEmpty()
                .When(query => query.Draft.SelectedFulfillment != Domain.Orders.Order.Pickup && !CheckoutEvaluation.IsGuest(query.UserId))
                .WithMessage("addressId is required for delivery.");
            RuleFor(query => query.Draft.Lines).Must(lines => lines is { Count: >= 1 });
            RuleFor(query => query.Draft.Lines).Must(lines => lines is not { Count: > MaxGuestLines })
                .When(query => CheckoutEvaluation.IsGuest(query.UserId))
                .WithMessage($"A guest cart can have at most {MaxGuestLines} lines.");
            RuleForEach(query => query.Draft.Lines).ChildRules(line =>
            {
                line.RuleFor(l => l.FoodId).NotEmpty();
                line.RuleFor(l => l.Qty).GreaterThan(0);
            });
            RuleFor(query => query.Draft.PayMethod).Must(method => method is "cash" or "online");
            RuleFor(query => query.Draft.Note).MaximumLength(MaxNoteLength);
            RuleFor(query => query.Draft.Recipient).Must(recipient =>
                    recipient is null || recipient.Mode is not "other" || recipient.Name is { Length: <= 60 })
                .When(query => query.Draft.SelectedFulfillment != Domain.Orders.Order.Pickup)
                .WithMessage("The recipient name is too long.");
        });
    }
}

public sealed class QuoteCheckoutHandler(IRestaurantCatalog catalog, ICustomerAddressQuery addresses,
    IServiceAreaQuery areas, IPaymentAvailability payment, IPromoEvaluator promotions,
    ICustomerOrderHistory? history = null, IPromoQuoteState? promoQuotes = null, IRestaurantCashDebtGate? debtGate = null,
    ICheckoutQuoteStore? checkoutQuotes = null, IOrderPausePolicy? pauses = null)
    : IQueryHandler<QuoteCheckoutQuery, Result<CheckoutQuote>>
{
    public async ValueTask<Result<CheckoutQuote>> Handle(QuoteCheckoutQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var evaluated = await CheckoutEvaluation.EvaluateAsync(query.UserId, query.Draft, catalog, addresses, areas,
            payment, promotions, cancellationToken, history, debtGate, pauses);
        if (evaluated.IsFailure)
        {
            return evaluated.Error;
        }

        var quote = evaluated.Value.Quote;
        var guest = CheckoutEvaluation.IsGuest(query.UserId);
        if (!guest && promoQuotes is not null && !string.IsNullOrWhiteSpace(query.Draft.PromoCode))
        {
            var discount = quote.Promo.Status == "ok" ? (long?)quote.Promo.Discount : null;
            var remembered = await promoQuotes.TryRememberAsync(query.UserId, query.Draft.RestaurantId,
                query.Draft.PromoCode, discount, cancellationToken);
            if (!remembered && discount is not null)
            {
                quote = quote.WithoutPromo();
            }
        }

        if (query.Draft.SelectedFulfillment == Domain.Orders.Order.Pickup
            && await catalog.OrderInfoAsync(query.Draft.RestaurantId, cancellationToken) is { } pickup)
        {
            quote = quote with { Pickup = PickupQuoteDto.From(pickup) };
        }

        // A guest cannot place an order, so there is no quote to come back to.
        return guest || checkoutQuotes is null
            ? quote
            : await checkoutQuotes.IssueAsync(query.UserId, query.Draft, quote, cancellationToken);
    }
}
