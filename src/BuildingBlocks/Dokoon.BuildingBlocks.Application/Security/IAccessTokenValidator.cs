namespace Dokoon.BuildingBlocks.Application.Security;

/// <summary>Who an access token belongs to. Never carries the token itself.</summary>
public sealed record AccessPrincipal(Guid UserId, string Audience, Guid SessionId);

/// <summary>
/// Resolves an opaque access token to its session. Implemented by the Identity module; the host only
/// knows this interface, so authentication works without the host referencing a module.
/// </summary>
public interface IAccessTokenValidator
{
    /// <returns>null for an unknown, expired, rotated or revoked token.</returns>
    Task<AccessPrincipal?> ValidateAsync(string token, CancellationToken ct);
}
