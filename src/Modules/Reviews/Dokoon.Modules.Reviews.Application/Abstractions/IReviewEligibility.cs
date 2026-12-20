// TDD skeleton (E9)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Reviews.Application.Abstractions;

public interface IReviewEligibility
{
    Task<Result> CheckAsync(Guid userId, Guid foodId, CancellationToken ct);
}
