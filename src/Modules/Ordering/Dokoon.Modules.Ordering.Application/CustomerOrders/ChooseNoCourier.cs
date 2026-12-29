using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.CustomerOrders;

public sealed record ChooseNoCourier(Guid OrderId, Guid UserId, string? Choice) : ICommand<Result<CustomerOrderDto>>;

public interface INoCourierChoiceOrderStore
{
    Task<Order?> LockAsync(Guid orderId, Guid? customerUserId, CancellationToken ct);
}

public sealed class ChooseNoCourierValidator : AbstractValidator<ChooseNoCourier>
{
    public ChooseNoCourierValidator()
    {
        RuleFor(request => request.OrderId).NotEmpty();
        RuleFor(request => request.UserId).NotEmpty();
        RuleFor(request => request.Choice).Must(choice => choice is "WAIT" or "PICKUP" or "CANCEL");
    }
}

public sealed class ChooseNoCourierHandler(INoCourierChoiceOrderStore orders, INoCourierChoiceLedger dispatch,
    IOrderDispatchSearchReader searches, IRestaurantCards cards, IRestaurantCatalog catalog)
    : ICommandHandler<ChooseNoCourier, Result<CustomerOrderDto>>
{
    private static readonly Error InvalidTransition = new("INVALID_TRANSITION",
        "This order can no longer change its delivery method or be canceled here.", ErrorKind.Conflict);

    public async ValueTask<Result<CustomerOrderDto>> Handle(ChooseNoCourier request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var order = await orders.LockAsync(request.OrderId, request.UserId, cancellationToken);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        if (order.NoCourierChoice != request.Choice)
        {
            if (!ListCustomerOrdersHandler.IsLoghmechiDelivery(order) || order.Status is not (OrderStatus.Preparing or OrderStatus.Ready))
            {
                return InvalidTransition;
            }

            var claimed = await dispatch.ClaimAsync(order.Id, request.Choice!, cancellationToken);
            if (claimed.IsFailure)
            {
                return claimed.Error;
            }

            if (claimed.Value.Choice != "WAIT")
            {
                var applied = order.ApplyNoCourierChoice(claimed.Value.Id, claimed.Value.Choice, claimed.Value.At);
                if (applied.IsFailure)
                {
                    return applied.Error;
                }
            }
        }

        var byRestaurant = await cards.CardsAsync([order.RestaurantId], null, request.UserId, cancellationToken);
        var state = ListCustomerOrdersHandler.IsLoghmechiDelivery(order)
            ? (await searches.GetSearchesAsync([order.Id], cancellationToken)).GetValueOrDefault(order.Id) : null;
        return order.ToDto(ListCustomerOrdersHandler.Card(byRestaurant, order), state,
            await CustomerOrderMapping.PickupAsync(order, catalog, cancellationToken));
    }
}
