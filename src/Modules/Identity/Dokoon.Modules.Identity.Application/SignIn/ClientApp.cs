using Dokoon.Modules.Identity.Domain.Sessions;

namespace Dokoon.Modules.Identity.Application.SignIn;

/// <summary>
/// The app a person signs in to. The endpoints know this, not the domain's <see cref="Audience"/>:
/// fleet managers and admins sign in through their own flows (B-14, B-30).
/// </summary>
public enum ClientApp { Customer, Restaurant, Courier, FleetManager, Admin }

public static class ClientAppAudience
{
    public static Audience ToAudience(this ClientApp app) => app switch
    {
        ClientApp.Customer => Audience.Customer,
        ClientApp.Restaurant => Audience.Restaurant,
        ClientApp.Courier => Audience.Courier,
        ClientApp.FleetManager => Audience.FleetManager,
        ClientApp.Admin => Audience.Admin,
        _ => throw new ArgumentOutOfRangeException(nameof(app), app, "Unknown app."),
    };
}
