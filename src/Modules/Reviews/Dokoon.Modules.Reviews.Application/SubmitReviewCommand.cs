// TDD skeleton (E9)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Reviews.Application;

public sealed record SubmitReviewCommand(Guid UserId, Guid FoodId, int Stars, string? Text) : ICommand<Result>;

public sealed class SubmitReviewCommandValidator : AbstractValidator<SubmitReviewCommand>;

public sealed class SubmitReviewCommandHandler : ICommandHandler<SubmitReviewCommand, Result>
{
    public ValueTask<Result> Handle(SubmitReviewCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
