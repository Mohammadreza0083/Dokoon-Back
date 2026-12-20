using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Reviews.Application.Abstractions;

public interface IReviewStore
{
    Task<Result> AddAsync(FoodReview review, CancellationToken ct);
    Task<ReviewPageDto> PageAsync(Guid foodId, CursorPosition? cursor, CancellationToken ct);
}

public interface IReviewModerationStore
{
    Task<Result> ChangeStatusAsync(Guid reviewId, ReviewStatus status, CancellationToken ct);
}
