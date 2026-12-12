using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.Modules.Ordering.Domain.Pricing;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.Checkout;

public sealed record CheckoutLine(Guid FoodId, int Qty, IReadOnlyList<Guid> OptionIds, long? ClientUnitPrice = null);
public sealed record RecipientDraft(string Mode, string? Name = null, string? Phone = null);
public sealed record CheckoutDraft(Guid RestaurantId, Guid AddressId, IReadOnlyList<CheckoutLine> Lines,
    string PayMethod, RecipientDraft? Recipient = null, string? Note = null, string? PromoCode = null);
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
            RuleFor(query => query.Draft.AddressId).NotEmpty();
            RuleFor(query => query.Draft.Lines).Must(lines => lines is { Count: >= 1 and <= MaxLines });
            RuleForEach(query => query.Draft.Lines).ChildRules(line =>
            {
                line.RuleFor(l => l.FoodId).NotEmpty();
                line.RuleFor(l => l.Qty).InclusiveBetween(1, MaxQuantity);
            });
            RuleFor(query => query.Draft.PayMethod).Must(method => method is "cash" or "online");
            RuleFor(query => query.Draft.Note).MaximumLength(MaxNoteLength);
            RuleFor(query => query.Draft.Recipient).Must(recipient =>
                    recipient is null || recipient.Mode is not "other" || (recipient.Name is { Length: <= 60 }))
                .WithMessage("The recipient name is too long.");
        });
    }
}

public sealed class QuoteCheckoutHandler(IRestaurantCatalog catalog, ICustomerAddressQuery addresses,
    IServiceAreaQuery areas, IPaymentAvailability payment, IPromotionPricing promotions)
    : IQueryHandler<QuoteCheckoutQuery, Result<CheckoutQuote>>
{
    public async ValueTask<Result<CheckoutQuote>> Handle(QuoteCheckoutQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var draft = query.Draft;
        if (draft is null)
        {
            return CommonErrors.BadRequest;
        }

        var restaurant = await catalog.GetForCheckoutAsync(draft.RestaurantId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.NotFound;
        }

        if (!restaurant.Open)
        {
            return OrderingErrors.RestaurantClosed;
        }

        var address = await addresses.GetOwnedAsync(draft.AddressId, query.UserId, cancellationToken);
        if (address is null)
        {
            return OrderingErrors.AddressInvalid;
        }

        var city = await areas.CityAtAsync(address.Location, cancellationToken);
        if (city != restaurant.CityId || !await catalog.DeliversToAsync(draft.RestaurantId, address.Location, cancellationToken))
        {
            return OrderingErrors.OutOfZone;
        }

        var foods = await catalog.FoodsForCheckoutAsync(
            (draft.Lines ?? []).Select(line => line.FoodId).Distinct().ToArray(), cancellationToken);
        var menu = foods.Select(food => new MenuItem(food.Id, food.RestaurantId, food.Name, food.Price, food.Available,
            food.Groups.Select(group => new OptionGroup(group.Id, group.Min, group.Max,
                group.Options.Select(option => new MenuOption(option.Id, option.Name, option.PriceDelta, option.Available)).ToArray()))
                .ToArray())).ToArray();
        var lines = (draft.Lines ?? []).Select(line => new DraftLine(line.FoodId, line.Qty, line.OptionIds ?? [])).ToArray();
        var priced = OrderPricer.Price(
            new CartRestaurant(restaurant.Id, restaurant.AllowExtras, restaurant.DeliveryFee), menu, lines, discount: 0);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        var recipient = Recipient(draft.Recipient, address);
        if (recipient.IsFailure)
        {
            return recipient.Error;
        }

        var payMethods = new List<string>(2);
        if (restaurant.AllowCash)
        {
            payMethods.Add("cash");
        }

        if (await payment.AllowsOnlineAsync(restaurant.Id, cancellationToken))
        {
            payMethods.Add("online");
        }

        var promo = await promotions.QuoteAsync(
            string.IsNullOrWhiteSpace(draft.PromoCode) ? null : draft.PromoCode, priced.Value.ItemsTotal, cancellationToken);
        var cart = priced.Value;
        if (promo.Discount > 0)
        {
            var discounted = OrderPricer.Price(
                new CartRestaurant(restaurant.Id, restaurant.AllowExtras, restaurant.DeliveryFee), menu, lines, promo.Discount);
            if (discounted.IsFailure)
            {
                return discounted.Error;
            }

            cart = discounted.Value;
        }

        // Owner decision: there is no minimum order, so the restaurant's value is never enforced.
        return new CheckoutQuote(cart, promo, restaurant.EtaMin, restaurant.EtaMax, payMethods, MinOrder: 0, BelowMinBy: 0);
    }

    private static Result<(string Name, string Phone)> Recipient(RecipientDraft? recipient, CustomerAddressSnapshot address)
    {
        if (recipient is null || recipient.Mode == "self")
        {
            return (address.RecipientName, address.RecipientPhone);
        }

        if (recipient.Mode != "other")
        {
            return InvalidRecipient;
        }

        var name = recipient.Name?.Trim();
        var phone = PhoneNumber.Create(recipient.Phone);
        return name is { Length: >= 2 and <= 60 } && phone.IsSuccess
            ? (name, phone.Value.Value)
            : InvalidRecipient;
    }

    private static readonly Error InvalidRecipient = CommonErrors.Validation(
        new Dictionary<string, string[]> { ["recipient"] = ["A recipient name of 2..60 characters and a valid mobile number are required."] });
}
