namespace Dokoon.Modules.Catalog.Contracts;

public sealed record RestaurantManager(Guid ManagerUserId, string Name);

/// <summary>What other modules may ask about restaurants a person manages (Onboarding's registration guard).</summary>
public interface IManagedRestaurantDirectory
{
    /// <summary>The manager already runs an active restaurant (a seed one or an approved registration).</summary>
    Task<bool> HasActiveForManagerAsync(Guid managerUserId, CancellationToken ct);

    Task<RestaurantManager?> FindManagerAsync(Guid restaurantId, CancellationToken ct);
}
