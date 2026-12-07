using Dokoon.SharedKernel;

namespace Dokoon.Modules.Customers.Domain.Devices;

public static class PushChannels
{
    public const string Fcm = "fcm";
    public const string WebPush = "webpush";
    public const string Other = "other";
    public static readonly IReadOnlyList<string> All = [Fcm, WebPush, Other];
}

public static class PushPlatforms
{
    public const string Android = "android";
    public const string IosPwa = "ios-pwa";
    public const string Web = "web";
    public static readonly IReadOnlyList<string> All = [Android, IosPwa, Web];
}

/// <summary>
/// A push target of a customer. The token is stored only encrypted (<see cref="TokenCipher"/>) plus a keyed
/// hash for lookup (<see cref="TokenHash"/>); it never reaches a log.
/// </summary>
public sealed class PushDevice : Entity<Guid>
{
    /// <summary>Per customer. Registering one more replaces the least recently seen.</summary>
    public const int MaxPerCustomer = 10;

    private PushDevice() { }

    public Guid UserId { get; private set; }
    public Guid? SessionId { get; private set; }
    public string Channel { get; private set; } = string.Empty;
    public string? Platform { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public string TokenCipher { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }

    public static PushDevice Register(Guid userId, string channel, string? platform, string tokenHash, string tokenCipher, DateTimeOffset now, Guid? sessionId = null)
        => new()
        {
            Id = Ids.New(),
            UserId = userId,
            SessionId = sessionId,
            Channel = channel,
            Platform = platform,
            TokenHash = tokenHash,
            TokenCipher = tokenCipher,
            CreatedAt = now,
            LastSeenAt = now,
        };

    /// <summary>Same token registered again (possibly by another customer on a shared phone): moves it to <paramref name="userId"/>.</summary>
    public void Refresh(Guid userId, string channel, string? platform, DateTimeOffset now, Guid? sessionId = null)
    {
        UserId = userId;
        SessionId = sessionId;
        Channel = channel;
        Platform = platform;
        LastSeenAt = now;
    }
}
