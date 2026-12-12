// TDD skeleton (E7)
using Dokoon.Modules.Dispatch.Application.Active;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Offers;


public sealed record AcceptOfferCommand(Guid OfferId) : ICommand<Result<ActiveOrderDto>>;

public sealed class AcceptOfferCommandValidator : AbstractValidator<AcceptOfferCommand> { }

public sealed class AcceptOfferCommandHandler : ICommandHandler<AcceptOfferCommand, Result<ActiveOrderDto>>
{
    public ValueTask<Result<ActiveOrderDto>> Handle(AcceptOfferCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
