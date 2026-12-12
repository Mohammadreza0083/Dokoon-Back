// TDD skeleton (E8)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.CustomerOrders;

public sealed record RetryPaymentCommand(Guid OrderId) : ICommand<Result<PaymentInitDto>>;

public sealed class RetryPaymentCommandValidator : AbstractValidator<RetryPaymentCommand>
{
}

public sealed class RetryPaymentCommandHandler : ICommandHandler<RetryPaymentCommand, Result<PaymentInitDto>>
{
    public ValueTask<Result<PaymentInitDto>> Handle(RetryPaymentCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed record PaymentInitDto(string Provider, string RedirectUrl, DateTimeOffset ExpiresAt);
