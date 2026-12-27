namespace Dokoon.Modules.Onboarding.Contracts;

/// <summary>Returns approved couriers eligible to work in a city explicitly assigned by Onboarding.</summary>
public interface ICityCourierRoster
{
    /// <summary>Independent couriers use their own city; fleet couriers use their active fleet's city.</summary>
    Task<IReadOnlyList<Guid>> ApprovedUserIdsAsync(Guid cityId, CancellationToken ct);
}
