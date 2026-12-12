// TDD skeleton (E8)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Payments.Application.Payments;

public sealed record HandleCallbackCommand(string Provider, IReadOnlyDictionary<string, string> Query) : ICommand<Result<Uri>>;

public sealed class HandleCallbackCommandValidator : AbstractValidator<HandleCallbackCommand>
{
}

public sealed class HandleCallbackCommandHandler : ICommandHandler<HandleCallbackCommand, Result<Uri>>
{
    public ValueTask<Result<Uri>> Handle(HandleCallbackCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
