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
    string Fulfillment = Domain.Orders.Order.Delivery);
public sealed record CheckoutQuote(PricedCart Cart, PromotionQuote Promo, int EtaMin, int EtaMax,
    IReadOnlyList<string> PayMethods, long MinOrder, long BelowMinBy);

public sealed record QuoteCheckoutQuery(Guid UserId, CheckoutDraft Draft) : IQuery<Result<CheckoutQuote>>;

public sealed class QuoteCheckoutQueryValidator : AbstractValidator<QuoteCheckoutQuery>
{
    public const int MaxLines = 30;
    public const int MaxQuantity = 20;
    public const int MaxNoteLength = 300;

    public QuoteCheckoutQueryValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
        RuleFor(query => query.Draft).NotNull();
        When(query => query.Draft is not null, () =>
        {
            RuleFor(query => query.Draft.RestaurantId).NotEmpty();
            RuleFor(query => query.Draft.Fulfillment).Must(fulfillment => fulfillment is Domain.Orders.Order.Delivery or Domain.Orders.Order.Pickup)
                .WithMessage("fulfillment must be delivery or pickup.");
            RuleFor(query => query.Draft.AddressId).NotEmpty()
                .When(query => query.Draft.Fulfillment != Domain.Orders.Order.Pickup)
                .WithMessage("addressId is required for delivery.");
            RuleFor(query => query.Draft.Lines).Must(lines => lines is { Count: >= 1 and <= MaxLines });
            RuleForEach(query => query.Draft.Lines).ChildRules(line =>
            {
                line.RuleFor(l => l.FoodId).NotEmpty();
                line.RuleFor(l => l.Qty).InclusiveBetween(1, MaxQuantity);
            });
            RuleFor(query => query.Draft.PayMethod).Must(method => method is "cash" or "online");
            RuleFor(query => query.Draft.Note).MaximumLength(MaxNoteLength);
            RuleFor(query => query.Draft.Recipient).Must(recipient =>
                    recipient is null || recipient.Mode is not "other" || recipient.Name is { Length: <= 60 })
                .When(query => query.Draft.Fulfillment != Domain.Orders.Order.Pickup)
                .WithMessage("The recipient name is too long.");
        });
    }
}

public sealed class QuoteCheckoutHandler(IRestaurantCatalog catalog, ICustomerAddressQuery addresses,
    IServiceAreaQuery areas, IPaymentAvailability payment, IPromoEvaluator promotions,
    ICustomerOrderHistory? history = null, IPromoQuoteState? promoQuotes = null, IRestaurantCashDebtGate? debtGate = null)
    : IQueryHandler<QuoteCheckoutQuery, Result<CheckoutQuote>>
{
    public async ValueTask<Result<CheckoutQuote>> Handle(QuoteCheckoutQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var evaluated = await CheckoutEvaluation.EvaluateAsync(query.UserId, query.Draft, catalog, addresses, areas,
            payment, promotions, cancellationToken, history, debtGate);
        if (evaluated.IsFailure)
        {
            return evaluated.Error;
        }

        var quote = evaluated.Value.Quote;
        if (promoQuotes is not null && !string.IsNullOrWhiteSpace(query.Draft.PromoCode))
        {
            var discount = quote.Promo.Status == "ok" ? (long?)quote.Promo.Discount : null;
            var remembered = await promoQuotes.TryRememberAsync(query.UserId, query.Draft.RestaurantId,
                query.Draft.PromoCode, discount, cancellationToken);
            if (!remembered && discount is not null)
            {
                return quote with
                {
                    Cart = quote.Cart with { Discount = 0, Total = quote.Cart.Total + quote.Cart.Discount },
                    Promo = new PromotionQuote("err", "PROMO_INVALID", 0),
                };
            }
        }

        return quote;
    }
}
