// TDD skeleton (E7)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Presence;


public sealed record SetCourierStatusCommand(bool Online) : ICommand<Result<CourierStatusDto>>;

public sealed record CourierStatusDto(bool Online);

public sealed class SetCourierStatusCommandValidator : AbstractValidator<SetCourierStatusCommand> { }

public sealed class SetCourierStatusCommandHandler : ICommandHandler<SetCourierStatusCommand, Result<CourierStatusDto>>
{
    public ValueTask<Result<CourierStatusDto>> Handle(SetCourierStatusCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
