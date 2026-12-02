namespace Dokoon.Modules.Identity.Application.Sessions;

/// <summary>The plain tokens exist only in this value, once, on their way to the client.</summary>
public sealed record SessionTokens(string AccessToken, string RefreshToken, int ExpiresInSec, bool IsNewUser, Guid UserId);
