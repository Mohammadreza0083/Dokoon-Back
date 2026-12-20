using Dokoon.SharedKernel;

namespace Dokoon.BuildingBlocks.Application.Security;

/// <summary>Effective city scope from the admin's trusted assignment. A null CityId grants explicitly global access.</summary>
public sealed record AdminCityScope(Guid? CityId)
{
    public bool Allows(Guid? cityId) => CityId is null || CityId == cityId;
}

/// <summary>Resolve the admin's effective data scope. An absent assignment denies access.</summary>
public interface IAdminCityScope
{
    Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct);
}

/// <summary>Reauthenticate an active admin for a sensitive mutation without persisting the supplied password.</summary>
public interface IAdminRiskConfirmation
{
    Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct);
}
