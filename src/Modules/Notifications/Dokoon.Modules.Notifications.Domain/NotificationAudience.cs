namespace Dokoon.Modules.Notifications.Domain;

public static class NotificationAudience
{
    public const string Customer = "customer";
    public const string Restaurant = "restaurant";
    public const string Courier = "courier";

    /// <summary>One partner account, addressed by user id and reached by SMS only: no in-app inbox lists it.</summary>
    public const string Partner = "partner";
}
