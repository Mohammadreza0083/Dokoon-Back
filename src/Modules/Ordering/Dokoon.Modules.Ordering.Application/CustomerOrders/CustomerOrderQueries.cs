using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Application.Checkout;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Domain.Pricing;
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.CustomerOrders;

// ---- List ----
public sealed record ListCustomerOrdersQuery(Guid UserId, string Tab, PageRequest Page) : IQuery<Result<CustomerOrderPageDto>>;

public sealed class ListCustomerOrdersQueryValidator : AbstractValidator<ListCustomerOrdersQuery>
{
    public ListCustomerOrdersQueryValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
        RuleFor(query => query.Tab).Must(tab => tab is "active" or "past");
        RuleFor(query => query.Page).NotNull().SetValidator(new PageRequestValidator());
    }
}

public sealed class ListCustomerOrdersHandler(ICustomerOrderStore orders, IRestaurantCards cards, IOrderDispatchSearchReader dispatch)
    : IQueryHandler<ListCustomerOrdersQuery, Result<CustomerOrderPageDto>>
{
    public async ValueTask<Result<CustomerOrderPageDto>> Handle(ListCustomerOrdersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var after = CursorCodec.TryDecode(query.Page.Cursor, out var position) ? position : (CursorPosition?)null;
        var rows = await orders.ListAsync(query.UserId, query.Tab == "active", after, query.Page.Limit + 1, cancellationToken);
        var page = rows.Take(query.Page.Limit).ToArray();
        if (page.Length == 0)
        {
            return new CustomerOrderPageDto([], null);
        }

        var byRestaurant = await cards.CardsAsync(page.Select(order => order.RestaurantId).Distinct().ToArray(), null,
            query.UserId, cancellationToken);
        var last = page[^1];
        var searches = await dispatch.GetSearchesAsync(page.Where(IsLoghmechiDelivery).Select(order => order.Id).ToArray(), cancellationToken);
        return new CustomerOrderPageDto(page.Select(order => order.ToDto(Card(byRestaurant, order),
            searches.GetValueOrDefault(order.Id))).ToArray(),
            rows.Count > query.Page.Limit ? CursorCodec.Encode(new CursorPosition(last.PlacedAt, last.Id)) : null);
    }

    internal static bool IsLoghmechiDelivery(Order order)
        => order.Fulfillment == Order.Delivery && order.CourierMode == Order.CourierLoghmechi;

    internal static RestaurantCardDto Card(IReadOnlyDictionary<Guid, RestaurantCardDto> cards, Order order)
        => cards.TryGetValue(order.RestaurantId, out var card)
            ? card
            : new RestaurantCardDto { Id = order.RestaurantId, Name = order.RestaurantName };
}

// ---- Detail ----
public sealed record GetCustomerOrderQuery(Guid UserId, Guid OrderId) : IQuery<Result<CustomerOrderDto>>;

public sealed class GetCustomerOrderQueryValidator : AbstractValidator<GetCustomerOrderQuery>
{
    public GetCustomerOrderQueryValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
        RuleFor(query => query.OrderId).NotEmpty();
    }
}

public sealed class GetCustomerOrderHandler(ICustomerOrderStore orders, IRestaurantCards cards, IOrderDispatchSearchReader dispatch, IRestaurantCatalog catalog)
    : IQueryHandler<GetCustomerOrderQuery, Result<CustomerOrderDto>>
{
    public async ValueTask<Result<CustomerOrderDto>> Handle(GetCustomerOrderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var order = await orders.FindOwnedAsync(query.OrderId, query.UserId, cancellationToken);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        var byRestaurant = await cards.CardsAsync([order.RestaurantId], null, query.UserId, cancellationToken);
        var searches = ListCustomerOrdersHandler.IsLoghmechiDelivery(order)
            ? await dispatch.GetSearchesAsync([order.Id], cancellationToken) : null;
        return order.ToDto(ListCustomerOrdersHandler.Card(byRestaurant, order), searches?.GetValueOrDefault(order.Id),
            await CustomerOrderMapping.PickupAsync(order, catalog, cancellationToken));
    }
}

// ---- Reorder ----
public sealed record ReorderQuery(Guid UserId, Guid OrderId) : IQuery<Result<QuoteDto>>;

public sealed class ReorderQueryValidator : AbstractValidator<ReorderQuery>
{
    public ReorderQueryValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
        RuleFor(query => query.OrderId).NotEmpty();
    }
}

/// <summary>Old lines with today's prices: the same pricer as the quote, but a closed restaurant still answers.</summary>
public sealed class ReorderHandler(ICustomerOrderStore orders, IRestaurantCatalog catalog, ICustomerAddressQuery addresses,
    IServiceAreaQuery areas, IPaymentAvailability payment, IPromoEvaluator promotions)
    : IQueryHandler<ReorderQuery, Result<QuoteDto>>
{
    public async ValueTask<Result<QuoteDto>> Handle(ReorderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var order = await orders.FindOwnedAsync(query.OrderId, query.UserId, cancellationToken);
        if (order is null || !await catalog.IsVisibleAsync(order.RestaurantId, cancellationToken))
        {
            return CommonErrors.NotFound;
        }

        var restaurant = await catalog.GetForCheckoutAsync(order.RestaurantId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.NotFound;
        }

        // The old address decides the zone only while it still belongs to the customer.
        var address = await addresses.GetOwnedAsync(order.Address.Id, query.UserId, cancellationToken);
        if (address is not null)
        {
            var city = await areas.CityAtAsync(address.Location, cancellationToken);
            if (city != restaurant.CityId || !await catalog.DeliversToAsync(restaurant.Id, address.Location, cancellationToken))
            {
                return OrderingErrors.OutOfZone;
            }

            restaurant = restaurant.DeliveringTo(address.Location);
        }

        var foods = await catalog.FoodsForCheckoutAsync(order.Lines.Select(line => line.FoodId).Distinct().ToArray(), cancellationToken);
        var menu = foods.Select(food => new MenuItem(food.Id, food.RestaurantId, food.Name, food.Price, food.Available,
            food.Groups.Select(group => new OptionGroup(group.Id, group.Min, group.Max,
                group.Options.Select(option => new MenuOption(option.Id, option.Name, option.PriceDelta, option.Available)).ToArray()))
                .ToArray())).ToArray();
        var lines = order.Lines.Select(line => new DraftLine(line.FoodId, line.Qty, line.Options.Select(option => option.Id).ToArray())).ToArray();
        var priced = OrderPricer.Price(new CartRestaurant(restaurant.Id, restaurant.AllowExtras, restaurant.DeliveryFee), menu, lines, discount: 0);
        if (priced.IsFailure)
        {
            return priced.Error;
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

        var evaluation = await promotions.EvaluateAsync(null,
            new PromoContext(order.CustomerUserId, restaurant.Id, restaurant.CityId, priced.Value.ItemsTotal, HasPriorOrder: false),
            cancellationToken);
        var promo = new PromotionQuote(evaluation.Status, evaluation.Reason, evaluation.Discount);
        var cart = priced.Value;
        if (promo.Discount > 0)
        {
            var discounted = OrderPricer.Price(new CartRestaurant(restaurant.Id, restaurant.AllowExtras, restaurant.DeliveryFee),
                menu, lines, promo.Discount);
            if (discounted.IsFailure)
            {
                return discounted.Error;
            }

            cart = discounted.Value;
        }

        return new CheckoutQuote(cart, promo, restaurant.EtaMin, restaurant.EtaMax, payMethods, MinOrder: 0, BelowMinBy: 0).ToDto();
    }
}
