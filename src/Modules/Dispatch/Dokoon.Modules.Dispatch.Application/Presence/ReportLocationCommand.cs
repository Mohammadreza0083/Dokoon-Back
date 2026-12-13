// TDD skeleton (E7)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Presence;


public sealed record ReportLocationCommand(double Lat, double Lng, DateTimeOffset? At) : ICommand<Result>;

public sealed class ReportLocationCommandValidator : AbstractValidator<ReportLocationCommand> { }

public sealed class ReportLocationCommandHandler : ICommandHandler<ReportLocationCommand, Result>
{
    public ValueTask<Result> Handle(ReportLocationCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
