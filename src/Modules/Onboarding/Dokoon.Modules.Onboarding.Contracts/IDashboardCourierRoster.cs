namespace Dokoon.Modules.Onboarding.Contracts;

public interface IDashboardCourierRoster
{
    /// <returns>Null when the requested city's approved roster has no authoritative source.</returns>
    Task<IReadOnlyList<Guid>?> ApprovedUserIdsAsync(Guid? cityId, CancellationToken ct);
}
