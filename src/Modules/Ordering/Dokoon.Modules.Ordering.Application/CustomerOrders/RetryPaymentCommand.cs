using Dokoon.BuildingBlocks.Application;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.CustomerOrders;

/// <summary>
/// Starts a new payment attempt for the customer's own pending order, before its deadline.
/// The user id travels in the command because only the endpoint sees the principal.
/// </summary>
public sealed record RetryPaymentCommand(Guid OrderId, Guid UserId) : ICommand<Result<PaymentInitDto>>, INonTransactionalCommand;

public sealed class RetryPaymentCommandValidator : AbstractValidator<RetryPaymentCommand>
{
    public RetryPaymentCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.UserId).NotEmpty();
    }
}

public sealed class RetryPaymentCommandHandler(ICustomerOrderStore orders, IPaymentInitiator payments,
    TimeProvider clock) : ICommandHandler<RetryPaymentCommand, Result<PaymentInitDto>>
{
    public async ValueTask<Result<PaymentInitDto>> Handle(RetryPaymentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var order = await orders.FindOwnedAsync(request.OrderId, request.UserId, cancellationToken);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        if (order.Status != OrderStatus.PendingPayment || order.PaymentDeadline is not { } deadline
            || clock.GetUtcNow() >= deadline)
        {
            return OrderingErrors.OrderNotPayable;
        }

        var started = await payments.StartAsync(new PaymentStartRequest(order.Id, order.CustomerUserId,
            order.Total, deadline, order.RecipientPhone), cancellationToken);
        return started.IsSuccess
            ? new PaymentInitDto(started.Value.Provider, started.Value.RedirectUrl, started.Value.ExpiresAt)
            : started.Error;
    }
}

public sealed record PaymentInitDto(string Provider, string RedirectUrl, DateTimeOffset ExpiresAt);
