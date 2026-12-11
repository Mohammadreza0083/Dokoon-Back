// TDD skeleton (E6)
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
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

public sealed class QuoteCheckoutQueryValidator : AbstractValidator<QuoteCheckoutQuery>;

public sealed class QuoteCheckoutHandler(IRestaurantCatalog catalog, ICustomerAddressQuery addresses,
    IServiceAreaQuery areas, IPaymentAvailability payment, IPromotionPricing promotions)
    : IQueryHandler<QuoteCheckoutQuery, Result<CheckoutQuote>>
{
    public ValueTask<Result<CheckoutQuote>> Handle(QuoteCheckoutQuery query, CancellationToken cancellationToken)
    {
        _ = (catalog, addresses, areas, payment, promotions);
        throw new NotImplementedException();
    }
}
