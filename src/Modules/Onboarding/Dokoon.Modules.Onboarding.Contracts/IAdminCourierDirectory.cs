namespace Dokoon.Modules.Onboarding.Contracts;

/// <summary>Resolves the courier record exposed by admin routes to a Dispatch user id.</summary>
public interface IAdminCourierDirectory
{
    Task<Guid?> ResolveUserIdAsync(Guid courierId, CancellationToken ct);
}
