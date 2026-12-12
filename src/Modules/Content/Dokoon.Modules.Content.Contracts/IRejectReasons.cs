namespace Dokoon.Modules.Content.Contracts;

/// <summary>Reads the admin's rejection reasons for the restaurant panel.</summary>
public interface IRejectReasons
{
    /// <returns>The label of an active reason, or null when the id is unknown or inactive.</returns>
    Task<string?> LabelOfAsync(Guid id, CancellationToken ct);
}
