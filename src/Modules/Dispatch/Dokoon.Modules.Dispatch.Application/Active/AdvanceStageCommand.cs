// TDD skeleton (E7)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Active;


public sealed record AdvanceStageCommand(Guid OrderId, string Stage, IReadOnlyList<Guid>? CheckedItems) : ICommand<Result<ActiveOrderDto>>;

public sealed class AdvanceStageCommandValidator : AbstractValidator<AdvanceStageCommand> { }

public sealed class AdvanceStageCommandHandler : ICommandHandler<AdvanceStageCommand, Result<ActiveOrderDto>>
{
    public ValueTask<Result<ActiveOrderDto>> Handle(AdvanceStageCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
