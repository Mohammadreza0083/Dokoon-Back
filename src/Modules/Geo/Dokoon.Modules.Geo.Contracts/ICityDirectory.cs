namespace Dokoon.Modules.Geo.Contracts;

/// <summary>Which cities exist and are served (B-19 <c>PATCH /me cityId</c>).</summary>
public interface ICityDirectory
{
    /// <returns>True only for an existing, active city.</returns>
    Task<bool> IsActiveAsync(Guid cityId, CancellationToken ct);
}
