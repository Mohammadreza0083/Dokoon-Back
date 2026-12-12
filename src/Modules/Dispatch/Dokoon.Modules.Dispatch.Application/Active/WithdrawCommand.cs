// TDD skeleton (E7)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Active;


public sealed record WithdrawCommand(Guid OrderId, string Reason) : ICommand<Result>;

public sealed class WithdrawCommandValidator : AbstractValidator<WithdrawCommand> { }

public sealed class WithdrawCommandHandler : ICommandHandler<WithdrawCommand, Result>
{
    public ValueTask<Result> Handle(WithdrawCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
