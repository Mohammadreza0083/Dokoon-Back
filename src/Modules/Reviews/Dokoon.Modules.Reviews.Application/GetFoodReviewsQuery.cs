// TDD skeleton (E9)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Reviews.Application;

public sealed record ReviewDto(Guid Id, string UserName, int Stars, string Text, DateTimeOffset CreatedAt);
public sealed record ReviewPageDto(double Average, int Count, IReadOnlyList<int> Distribution, IReadOnlyList<ReviewDto> Items, string? NextCursor);

public sealed record GetFoodReviewsQuery(Guid FoodId, string? Cursor) : IQuery<Result<ReviewPageDto>>;

public sealed class GetFoodReviewsQueryValidator : AbstractValidator<GetFoodReviewsQuery>;

public sealed class GetFoodReviewsQueryHandler : IQueryHandler<GetFoodReviewsQuery, Result<ReviewPageDto>>
{
    public ValueTask<Result<ReviewPageDto>> Handle(GetFoodReviewsQuery request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
