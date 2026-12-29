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
        RuleFor(command => command.ReasonId).NotEmpty().MaximumLength(ReasonIds.MaxLength);
    }
}

public sealed class CancelPreparingOrderCommandValidator : AbstractValidator<CancelPreparingOrderCommand>
{
    public CancelPreparingOrderCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ManagerId).NotEmpty();
        RuleFor(command => command.ReasonId).NotEmpty().MaximumLength(ReasonIds.MaxLength);
    }
}

public static class ReasonIds
{
    /// <summary>The admin chooses the ids; the order stores them in a column of this length.</summary>
    public const int MaxLength = 64;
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

        var reason = await UsableReasonAsync(command.OrderId, restaurantId.Value, command.ReasonId, cancellationToken);
        if (reason.IsFailure)
        {
            return reason.Error;
        }

        var rejected = await orders.RejectAsync(command.OrderId, restaurantId.Value, reason.Value.Id, reason.Value.Label,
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

        var reason = await UsableReasonAsync(command.OrderId, restaurantId.Value, command.ReasonId, cancellationToken);
        if (reason.IsFailure)
        {
            return reason.Error;
        }

        var canceled = await orders.CancelPreparingAsync(command.OrderId, restaurantId.Value, reason.Value.Id, reason.Value.Label,
            clock.GetUtcNow(), cancellationToken);
        return canceled.IsFailure ? canceled.Error : Progress(canceled.Value);
    }

    private async Task<Result<RejectReasonInfo>> UsableReasonAsync(Guid orderId, Guid restaurantId, string reasonId, CancellationToken ct)
    {
        var reason = (await reasons.ListAsync(ct)).FirstOrDefault(item => string.Equals(item.Id, reasonId, StringComparison.Ordinal));
        if (reason is null)
        {
            return UnknownReason;
        }

        // A missing or foreign order is reported by the state change itself.
        var order = await orders.GetOwnedAsync(orderId, restaurantId, ct);
        return order is not null && !reason.Applies(order.Fulfillment) ? WrongFulfillment : reason;
    }

    internal static AcceptedOrder Progress(Domain.Orders.Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new AcceptedOrder(order.Id, order.Status, order.EtaMin, order.EtaMax, order.PrepMinutes,
            order.RejectReasonLabel);
    }

    private static readonly Error UnknownReason = CommonErrors.Validation(
        new Dictionary<string, string[]> { ["reasonId"] = ["The reason is unknown."] });

    private static readonly Error WrongFulfillment = CommonErrors.Validation(
        new Dictionary<string, string[]> { ["reasonId"] = ["The reason does not apply to this kind of order."] });
}
