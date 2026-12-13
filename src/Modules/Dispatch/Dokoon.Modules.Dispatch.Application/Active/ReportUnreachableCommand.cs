// TDD skeleton (E7)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Active;


public sealed record ReportUnreachableCommand(Guid OrderId) : ICommand<Result>;

public sealed class ReportUnreachableCommandValidator : AbstractValidator<ReportUnreachableCommand> { }

public sealed class ReportUnreachableCommandHandler : ICommandHandler<ReportUnreachableCommand, Result>
{
    public ValueTask<Result> Handle(ReportUnreachableCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
