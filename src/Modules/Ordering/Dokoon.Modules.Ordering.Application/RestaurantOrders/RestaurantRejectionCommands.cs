using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.RestaurantOrders;

public sealed record RejectOrderCommand(Guid OrderId, Guid ManagerId, string ReasonId) : ICommand<Result<AcceptedOrder>>;

public sealed record CancelPreparingOrderCommand(Guid OrderId, Guid ManagerId, string ReasonId) : ICommand<Result<AcceptedOrder>>;

public sealed class RejectOrderCommandValidator : AbstractValidator<RejectOrderCommand>
{
    public RejectOrderCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ManagerId).NotEmpty();
        RuleFor(command => command.ReasonId).Must(ReasonIds.IsGuid).WithMessage("A reason id is required.");
    }
}

public sealed class CancelPreparingOrderCommandValidator : AbstractValidator<CancelPreparingOrderCommand>
{
    public CancelPreparingOrderCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ManagerId).NotEmpty();
        RuleFor(command => command.ReasonId).Must(ReasonIds.IsGuid).WithMessage("A reason id is required.");
    }
}

public static class ReasonIds
{
    public static bool IsGuid(string? value) => Guid.TryParse(value, out var id) && id != Guid.Empty;
}

public sealed class RestaurantRejectionHandler(IRestaurantCatalog catalog, IRestaurantOrderStore orders,
    IRejectReasons reasons, TimeProvider clock) :
    ICommandHandler<RejectOrderCommand, Result<AcceptedOrder>>,
    ICommandHandler<CancelPreparingOrderCommand, Result<AcceptedOrder>>
{
    public async ValueTask<Result<AcceptedOrder>> Handle(RejectOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var restaurantId = await catalog.RestaurantOfManagerAsync(command.ManagerId, cancellationToken);
        if (restaurantId is null)
        {
            return CommonErrors.Forbidden;
        }

        var label = await reasons.LabelOfAsync(Guid.Parse(command.ReasonId), cancellationToken);
        if (label is null)
        {
            return UnknownReason;
        }

        var rejected = await orders.RejectAsync(command.OrderId, restaurantId.Value, command.ReasonId, label,
            clock.GetUtcNow(), cancellationToken);
        return rejected.IsFailure ? rejected.Error : Progress(rejected.Value);
    }

    public async ValueTask<Result<AcceptedOrder>> Handle(CancelPreparingOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var restaurantId = await catalog.RestaurantOfManagerAsync(command.ManagerId, cancellationToken);
        if (restaurantId is null)
        {
            return CommonErrors.Forbidden;
        }

        var label = await reasons.LabelOfAsync(Guid.Parse(command.ReasonId), cancellationToken);
        if (label is null)
        {
            return UnknownReason;
        }

        var canceled = await orders.CancelPreparingAsync(command.OrderId, restaurantId.Value, command.ReasonId, label,
            clock.GetUtcNow(), cancellationToken);
        return canceled.IsFailure ? canceled.Error : Progress(canceled.Value);
    }

    internal static AcceptedOrder Progress(Domain.Orders.Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new AcceptedOrder(order.Id, order.Status, order.EtaMin, order.EtaMax, order.PrepMinutes,
            order.RejectReasonLabel);
    }

    private static readonly Error UnknownReason = CommonErrors.Validation(
        new Dictionary<string, string[]> { ["reasonId"] = ["The reason is unknown or inactive."] });
}
