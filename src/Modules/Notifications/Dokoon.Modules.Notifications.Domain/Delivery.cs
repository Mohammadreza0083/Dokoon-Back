namespace Dokoon.Modules.Notifications.Domain;

public sealed class Delivery
{
    public const string Sent = "sent";
    public const string Failed = "failed";
    public const string Skipped = "skipped";

    public Guid NotificationId { get; private set; }
    public string Channel { get; private set; } = string.Empty;
    public string TargetHash { get; private set; } = string.Empty;
    public string Status { get; private set; } = string.Empty;
    public int Attempts { get; private set; }

    public static Delivery For(Guid notification, string channel, string targetHash)
        => new() { NotificationId = notification, Channel = channel, TargetHash = targetHash };

    public void Record(string status)
    {
        Status = status;
        Attempts++;
    }
}
