namespace Dokoon.Modules.Catalog.Contracts;

public sealed record BannerTargetOption(string Id, string Name);
public sealed record BannerTargets(IReadOnlyList<BannerTargetOption> Restaurants, IReadOnlyList<BannerTargetOption> Categories);

/// <summary>Customer-visible restaurant and discovery category destinations.</summary>
public interface IBannerTargetCatalog
{
    Task<BannerTargets> ListAsync(Guid? cityId, CancellationToken ct);
    Task<string?> NameAsync(Guid cityId, string kind, Guid id, CancellationToken ct);
}
