// TDD skeleton (E7)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Offers;


public sealed record RejectOfferCommand(Guid OfferId) : ICommand<Result>;

public sealed class RejectOfferCommandValidator : AbstractValidator<RejectOfferCommand> { }

public sealed class RejectOfferCommandHandler : ICommandHandler<RejectOfferCommand, Result>
{
    public ValueTask<Result> Handle(RejectOfferCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
