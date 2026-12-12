// TDD skeleton (E8)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Payments.Application.Refunds;

public sealed record ReconcileCommand(DateOnly Day) : ICommand<Result<ReconciliationReport>>;

public sealed class ReconcileCommandValidator : AbstractValidator<ReconcileCommand>
{
}

public sealed class ReconcileCommandHandler : ICommandHandler<ReconcileCommand, Result<ReconciliationReport>>
{
    public ValueTask<Result<ReconciliationReport>> Handle(ReconcileCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed record ReconciliationReport(DateOnly Day, int Checked, int Recovered, int RefundsCreated, int Mismatches);
