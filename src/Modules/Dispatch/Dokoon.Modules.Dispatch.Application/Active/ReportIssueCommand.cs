// TDD skeleton (E7)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Active;


public sealed record ReportIssueCommand(Guid OrderId, string Reason) : ICommand<Result>;

public sealed class ReportIssueCommandValidator : AbstractValidator<ReportIssueCommand> { }

public sealed class ReportIssueCommandHandler : ICommandHandler<ReportIssueCommand, Result>
{
    public ValueTask<Result> Handle(ReportIssueCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
