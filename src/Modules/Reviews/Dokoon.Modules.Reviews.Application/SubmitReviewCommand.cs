using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Reviews.Application.Abstractions;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Reviews.Application;

public sealed record SubmitReviewCommand(Guid UserId, Guid FoodId, int Stars, string? Text) : ICommand<Result>;

public sealed class SubmitReviewCommandValidator : AbstractValidator<SubmitReviewCommand>
{
    public SubmitReviewCommandValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();
        RuleFor(command => command.FoodId).NotEmpty();
        RuleFor(command => command.Stars).InclusiveBetween(1, 5);
        RuleFor(command => command.Text == null ? null : command.Text.Trim())
            .Must(text => text == null || !text.Contains('\0'))
            .WithMessage("Review text must not contain a NUL character.")
            .MaximumLength(FoodReview.MaxTextLength)
            .OverridePropertyName(nameof(SubmitReviewCommand.Text));
    }
}

public sealed partial class SubmitReviewCommandHandler(
    IFoodLookup foods, IReviewEligibility eligibility, IBannedTerms bannedTerms, ICustomerNames names,
    IReviewStore reviews, IReviewSettings settings, TimeProvider clock, ILogger<SubmitReviewCommandHandler> logger)
    : ICommandHandler<SubmitReviewCommand, Result>
{
    public async ValueTask<Result> Handle(SubmitReviewCommand request, CancellationToken cancellationToken)
    {
        var restaurantId = await foods.RestaurantForFoodAsync(request.FoodId, cancellationToken);
        if (!restaurantId.HasValue)
        {
            return ReviewErrors.FoodNotFound;
        }

        var eligible = await eligibility.CheckAsync(request.UserId, request.FoodId, cancellationToken);
        if (eligible.IsFailure)
        {
            return eligible;
        }

        var text = string.IsNullOrWhiteSpace(request.Text) ? null : request.Text.Trim();
        var flags = ReviewTextFilter.Inspect(text, text is null ? [] : await bannedTerms.GetAsync(cancellationToken));
        var authorName = await names.ReviewerNameAsync(request.UserId, cancellationToken);
        var review = FoodReview.Submit(request.FoodId, restaurantId.Value, request.UserId, authorName, request.Stars, text,
            flags, await settings.AutoApproveAsync(cancellationToken), clock.GetUtcNow());
        var result = await reviews.AddAsync(review, cancellationToken);
        if (result.IsSuccess)
        {
            LogSubmitted(logger, review.FoodId, review.Stars, flags.BannedTerm, flags.Phone, flags.Link);
        }
        return result;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Food review submitted for {FoodId} with {Stars} stars (banned term {BannedTerm}, phone {Phone}, link {Link})")]
    private static partial void LogSubmitted(ILogger logger, Guid foodId, int stars, bool bannedTerm, bool phone, bool link);
}
