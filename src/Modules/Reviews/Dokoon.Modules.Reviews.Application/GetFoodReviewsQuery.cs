using Dokoon.Modules.Reviews.Application.Abstractions;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Reviews.Application;

public sealed record ReviewDto(Guid Id, string UserName, int Stars, string Text, DateTimeOffset CreatedAt);

public sealed record ReviewPageDto(double Average, int Count, IReadOnlyList<int> Distribution, IReadOnlyList<ReviewDto> Items, string? NextCursor);

public sealed record GetFoodReviewsQuery(Guid FoodId, string? Cursor) : IQuery<Result<ReviewPageDto>>;

public sealed class GetFoodReviewsQueryValidator : AbstractValidator<GetFoodReviewsQuery>
{
    public GetFoodReviewsQueryValidator()
    {
        RuleFor(query => query.FoodId).NotEmpty();
        RuleFor(query => query.Cursor).Must(cursor => ReviewCursor.TryDecode(cursor, out _))
            .When(query => query.Cursor is not null).WithMessage("The cursor is not valid.");
    }
}

public sealed class GetFoodReviewsQueryHandler(IFoodLookup foods, IReviewStore reviews)
    : IQueryHandler<GetFoodReviewsQuery, Result<ReviewPageDto>>
{
    public async ValueTask<Result<ReviewPageDto>> Handle(GetFoodReviewsQuery request, CancellationToken cancellationToken)
    {
        if (await foods.RestaurantForFoodAsync(request.FoodId, cancellationToken) is null)
        {
            return ReviewErrors.FoodNotFound;
        }

        return await reviews.PageAsync(request.FoodId,
            ReviewCursor.TryDecode(request.Cursor, out var cursor) ? cursor : null, cancellationToken);
    }
}
