using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Domain.Sessions;

/// <summary>
/// One generation of a login: an access token and a refresh token, stored only as keyed hashes.
/// Refreshing retires this row and starts the next generation in the same family.
/// </summary>
public sealed class Session : AggregateRoot<Guid>
{
    private Session() { }

    public Guid UserId { get; private set; }
    public Audience Audience { get; private set; }
    public Guid FamilyId { get; private set; }
    public DateTimeOffset FamilyStartedAt { get; private set; }
    public string AccessTokenHash { get; private set; } = string.Empty;
    public string RefreshTokenHash { get; private set; } = string.Empty;
    public DateTimeOffset AccessExpiresAt { get; private set; }
    public DateTimeOffset RefreshExpiresAt { get; private set; }
    public DateTimeOffset? RotatedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? RevokeReason { get; private set; }
    public string? DeviceId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static Session Start(Guid userId, Audience audience, string accessTokenHash, string refreshTokenHash, string? deviceId, DateTimeOffset now)
        => Create(userId, audience, Ids.New(), now, accessTokenHash, refreshTokenHash, deviceId, now);

    /// <summary>True while the access token may be used: not rotated, not revoked, not expired.</summary>
    public bool IsAccessValid(DateTimeOffset now) => RevokedAt is null && RotatedAt is null && now < AccessExpiresAt;

    /// <summary>Retires this generation and returns the next one. Fails for a reused, expired or revoked refresh token.</summary>
    public Result<Session> Rotate(string newAccessTokenHash, string newRefreshTokenHash, DateTimeOffset now)
    {
        if (RevokedAt is not null)
        {
            return SessionErrors.Revoked;
        }

        if (RotatedAt is not null)
        {
            return SessionErrors.RefreshReused;
        }

        if (now >= RefreshExpiresAt)
        {
            return SessionErrors.RefreshExpired;
        }

        RotatedAt = now;
        return Create(UserId, Audience, FamilyId, FamilyStartedAt, newAccessTokenHash, newRefreshTokenHash, DeviceId, now);
    }

    public void Revoke(string reason, DateTimeOffset now)
    {
        if (RevokedAt is not null)
        {
            return;
        }

        RevokedAt = now;
        RevokeReason = reason;
    }

    private static Session Create(
        Guid userId, Audience audience, Guid familyId, DateTimeOffset familyStartedAt,
        string accessTokenHash, string refreshTokenHash, string? deviceId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrEmpty(accessTokenHash);
        ArgumentException.ThrowIfNullOrEmpty(refreshTokenHash);

        // A rotation slides the refresh window, but never past the longest a login may last.
        var familyEnd = familyStartedAt + SessionPolicy.MaxFamilyLifetime(audience);
        var browser = SessionPolicy.IsAdminBrowser(audience, deviceId);
        var refreshEnd = now + (browser ? SessionPolicy.AdminBrowserIdleLifetime : SessionPolicy.RefreshLifetime(audience));
        var accessEnd = now + SessionPolicy.AccessLifetime;

        return new Session
        {
            Id = Ids.New(),
            UserId = userId,
            Audience = audience,
            FamilyId = familyId == Guid.Empty ? Ids.New() : familyId,
            FamilyStartedAt = familyStartedAt,
            AccessTokenHash = accessTokenHash,
            RefreshTokenHash = refreshTokenHash,
            AccessExpiresAt = browser && familyEnd < accessEnd ? familyEnd : accessEnd,
            RefreshExpiresAt = refreshEnd < familyEnd ? refreshEnd : familyEnd,
            DeviceId = deviceId,
            CreatedAt = now,
        };
    }
}
