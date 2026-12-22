namespace Dokoon.Modules.Onboarding.Contracts;

public interface IDashboardCourierRoster
{
    Task<IReadOnlyList<Guid>> ApprovedUserIdsAsync(CancellationToken ct);
}
