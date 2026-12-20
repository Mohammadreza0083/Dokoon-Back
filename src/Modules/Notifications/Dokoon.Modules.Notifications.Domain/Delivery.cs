// TDD skeleton (E9)
namespace Dokoon.Modules.Notifications.Domain;

public sealed class Delivery
{
    public Guid NotificationId { get; private set; }
    public string Channel { get; private set; } = string.Empty;
    public string TargetHash { get; private set; } = string.Empty;
    public string Status { get; private set; } = string.Empty;
    public int Attempts { get; private set; }
}
