namespace Dokoon.Modules.Identity.Contracts;

/// <summary>Read-only facts about users that other modules may show (B-19 <c>GET /me</c>).</summary>
public interface IUserDirectory
{
    /// <returns>The canonical phone (09xxxxxxxxx) of a user that is not deleted, or null.</returns>
    Task<string?> PhoneOfAsync(Guid userId, CancellationToken ct);
}
