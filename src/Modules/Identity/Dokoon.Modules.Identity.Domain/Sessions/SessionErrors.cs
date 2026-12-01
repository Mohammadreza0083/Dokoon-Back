using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Domain.Sessions;

public static class SessionErrors
{
    public static readonly Error Revoked = new("SESSION_REVOKED", "The session is no longer valid.", ErrorKind.Unauthorized);
    public static readonly Error RefreshExpired = new("REFRESH_EXPIRED", "The refresh token has expired.", ErrorKind.Unauthorized);

    /// <summary>A refresh token that was already rotated came back: it was copied. The caller revokes the family.</summary>
    public static readonly Error RefreshReused = new("REFRESH_REUSED", "The refresh token was already used.", ErrorKind.Unauthorized);
}
