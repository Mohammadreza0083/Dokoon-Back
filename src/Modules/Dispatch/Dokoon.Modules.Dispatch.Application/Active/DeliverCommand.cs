// TDD skeleton (E7)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Active;


public sealed record DeliverCommand(Guid OrderId, long? CashCollected) : ICommand<Result<DeliverResultDto>>;

public sealed record DeliverResultDto(long Earn, bool CashMismatch);

public sealed class DeliverCommandValidator : AbstractValidator<DeliverCommand> { }

public sealed class DeliverCommandHandler : ICommandHandler<DeliverCommand, Result<DeliverResultDto>>
{
    public ValueTask<Result<DeliverResultDto>> Handle(DeliverCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
