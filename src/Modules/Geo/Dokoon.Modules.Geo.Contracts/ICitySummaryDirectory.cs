namespace Dokoon.Modules.Geo.Contracts;

public sealed record CitySummary(Guid Id, string Name, bool Active);

/// <summary>Configured service cities, including inactive ones, for administrative settings.</summary>
public interface ICitySummaryDirectory
{
    Task<IReadOnlyList<CitySummary>> ListAsync(Guid? cityId, CancellationToken ct);
}
