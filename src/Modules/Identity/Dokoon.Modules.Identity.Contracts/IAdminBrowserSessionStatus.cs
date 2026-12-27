namespace Dokoon.Modules.Identity.Contracts;

/// <summary>Checks an admin browser session generation without extending its idle deadline.</summary>
public interface IAdminBrowserSessionStatus
{
    Task<bool> IsActiveAsync(Guid userId, Guid sessionId, CancellationToken ct);
}
