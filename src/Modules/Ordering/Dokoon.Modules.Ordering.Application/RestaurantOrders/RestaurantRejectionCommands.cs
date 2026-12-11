// TDD skeleton (E6)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.RestaurantOrders;

public sealed record RejectOrderCommand(Guid OrderId, Guid ManagerId, string ReasonId) : ICommand<Result>;

public sealed record CancelPreparingOrderCommand(Guid OrderId, Guid ManagerId, string ReasonId) : ICommand<Result>;

public sealed class RejectOrderCommandValidator : AbstractValidator<RejectOrderCommand>;

public sealed class CancelPreparingOrderCommandValidator : AbstractValidator<CancelPreparingOrderCommand>;

public sealed class RestaurantRejectionHandler :
    ICommandHandler<RejectOrderCommand, Result>,
    ICommandHandler<CancelPreparingOrderCommand, Result>
{
    public ValueTask<Result> Handle(RejectOrderCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();

    public ValueTask<Result> Handle(CancelPreparingOrderCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
