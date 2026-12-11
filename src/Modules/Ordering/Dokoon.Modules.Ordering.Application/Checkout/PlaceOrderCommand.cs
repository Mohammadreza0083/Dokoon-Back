// TDD skeleton (E6)
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.Checkout;

public sealed record PlacedOrder(Guid Id, string Number, string Status, int Step, long Discount, long Total,
    DateTimeOffset PlacedAt, DateTimeOffset AcceptDeadline);

public sealed record EvaluatedCheckout(CheckoutQuote Quote, RestaurantCheckoutSnapshot Restaurant,
    RestaurantOrderInfo RestaurantDetails, CustomerAddressSnapshot Address);

public interface IOrderCheckoutEvaluator
{
    Task<Result<EvaluatedCheckout>> EvaluateAsync(Guid userId, CheckoutDraft draft, CancellationToken ct);
}

public interface IOrderPlacementWriter
{
    Task<string> NextNumberAsync(CancellationToken ct);

    Task<Guid> AddAsync(OrderPlacement placement, CancellationToken ct);
}

public sealed record PlaceOrderCommand(Guid UserId, CheckoutDraft Draft) : ICommand<Result<PlacedOrder>>;

public sealed class PlaceOrderCommandValidator : AbstractValidator<PlaceOrderCommand>;

public sealed class PlaceOrderHandler(IOrderCheckoutEvaluator checkout, IOrderPlacementWriter orders,
    IAcceptDeadlinePolicy deadlinePolicy, TimeProvider clock) : ICommandHandler<PlaceOrderCommand, Result<PlacedOrder>>
{
    public ValueTask<Result<PlacedOrder>> Handle(PlaceOrderCommand command, CancellationToken cancellationToken)
    {
        _ = (checkout, orders, deadlinePolicy, clock);
        throw new NotImplementedException();
    }
}
