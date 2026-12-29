using Dokoon.Modules.Catalog.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.RestaurantOrders;

public sealed record ExtendOrderCommand(Guid OrderId, Guid ManagerId, int AddMinutes) : ICommand<Result<AcceptedOrder>>;

public sealed record MarkReadyOrderCommand(Guid OrderId, Guid ManagerId, string? Courier = null) : ICommand<Result<AcceptedOrder>>;

public sealed record HandOverOrderCommand(Guid OrderId, Guid ManagerId) : ICommand<Result<AcceptedOrder>>;

// TDD skeleton (E7)
public sealed record DeliverRestaurantOrderCommand(Guid OrderId, Guid ManagerId, long? CashCollected)
    : ICommand<Result<RestaurantOrderDto>>;

public sealed class DeliverRestaurantOrderCommandValidator : AbstractValidator<DeliverRestaurantOrderCommand>
{
    public DeliverRestaurantOrderCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ManagerId).NotEmpty();
        RuleFor(command => command.CashCollected).GreaterThanOrEqualTo(0);
    }
}

public sealed class ExtendOrderCommandValidator : AbstractValidator<ExtendOrderCommand>
{
    public ExtendOrderCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ManagerId).NotEmpty();
        RuleFor(command => command.AddMinutes).InclusiveBetween(1, 30);
    }
}

public sealed class MarkReadyOrderCommandValidator : AbstractValidator<MarkReadyOrderCommand>
{
    public MarkReadyOrderCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ManagerId).NotEmpty();
        RuleFor(command => command.Courier).Must(courier => courier is null or "loghmechi" or "own")
            .WithMessage("courier must be loghmechi or own.");
    }
}

public sealed class HandOverOrderCommandValidator : AbstractValidator<HandOverOrderCommand>
{
    public HandOverOrderCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ManagerId).NotEmpty();
    }
}

/// <summary>Preparation progress: extend, ready, handover. Each answers the order's new view.</summary>
public sealed class RestaurantProgressHandler(IRestaurantCatalog catalog, IRestaurantOrderStore orders, TimeProvider clock) :
    ICommandHandler<ExtendOrderCommand, Result<AcceptedOrder>>,
    ICommandHandler<MarkReadyOrderCommand, Result<AcceptedOrder>>,
    ICommandHandler<HandOverOrderCommand, Result<AcceptedOrder>>,
    ICommandHandler<DeliverRestaurantOrderCommand, Result<RestaurantOrderDto>>
{
    public async ValueTask<Result<AcceptedOrder>> Handle(ExtendOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await RestaurantIdAsync(command.ManagerId, cancellationToken) is not { } restaurantId)
        {
            return CommonErrors.Forbidden;
        }

        var extended = await orders.ExtendAsync(command.OrderId, restaurantId, command.AddMinutes, clock.GetUtcNow(), cancellationToken);
        return extended.IsFailure ? extended.Error : RestaurantRejectionHandler.Progress(extended.Value);
    }

    public async ValueTask<Result<AcceptedOrder>> Handle(MarkReadyOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await RestaurantIdAsync(command.ManagerId, cancellationToken) is not { } restaurantId)
        {
            return CommonErrors.Forbidden;
        }

        // The store resolves the restaurant default for deliveries; pickup never has a courier.
        var ready = await orders.MarkReadyAsync(command.OrderId, restaurantId, command.Courier, clock.GetUtcNow(), cancellationToken);
        if (ready.IsFailure)
        {
            return ready.Error;
        }

        // Only ready answers the new fields; the other actions keep their legacy JSON.
        return RestaurantRejectionHandler.Progress(ready.Value) with
        {
            Fulfillment = ready.Value.Fulfillment,
            CourierMode = ready.Value.CourierMode,
        };
    }

    public async ValueTask<Result<AcceptedOrder>> Handle(HandOverOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await RestaurantIdAsync(command.ManagerId, cancellationToken) is not { } restaurantId)
        {
            return CommonErrors.Forbidden;
        }

        var handedOver = await orders.HandOverAsync(command.OrderId, restaurantId, clock.GetUtcNow(), cancellationToken);
        return handedOver.IsFailure ? handedOver.Error : RestaurantRejectionHandler.Progress(handedOver.Value);
    }

    public async ValueTask<Result<RestaurantOrderDto>> Handle(DeliverRestaurantOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await RestaurantIdAsync(command.ManagerId, cancellationToken) is not { } restaurantId)
        {
            return CommonErrors.Forbidden;
        }

        var delivered = await orders.DeliverByRestaurantAsync(command.OrderId, restaurantId, command.CashCollected,
            clock.GetUtcNow(), cancellationToken);
        return delivered.IsFailure ? delivered.Error : delivered.Value.ToDto();
    }

    private async Task<Guid?> RestaurantIdAsync(Guid managerId, CancellationToken ct)
        => await catalog.RestaurantOfManagerAsync(managerId, ct);
}
