namespace Dokoon.Modules.Identity.Domain.Sessions;

public static class SessionPolicy
{
    public const string AdminBrowserDeviceId = "internal:admin-browser";
    public static readonly TimeSpan AdminBrowserIdleLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(15);

    private static readonly TimeSpan RefreshLifetimeDefault = TimeSpan.FromDays(30);
    private static readonly TimeSpan MaxFamilyLifetimeDefault = TimeSpan.FromDays(90);
    private static readonly TimeSpan AdminLifetime = TimeSpan.FromHours(12);

    public static bool IsAdminBrowser(Audience audience, string? deviceId)
        => audience == Audience.Admin && deviceId == AdminBrowserDeviceId;

    /// <summary>How long one refresh token stays usable after it was issued.</summary>
    public static TimeSpan RefreshLifetime(Audience audience) => audience == Audience.Admin ? AdminLifetime : RefreshLifetimeDefault;

    /// <summary>The longest a login may live through rotations before the person must sign in again.</summary>
    public static TimeSpan MaxFamilyLifetime(Audience audience) => audience == Audience.Admin ? AdminLifetime : MaxFamilyLifetimeDefault;
}
