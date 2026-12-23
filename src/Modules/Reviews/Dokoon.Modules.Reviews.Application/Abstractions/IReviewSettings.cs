namespace Dokoon.Modules.Reviews.Application.Abstractions;

public interface IReviewSettings
{
    Task<bool> AutoApproveAsync(CancellationToken ct);
}
