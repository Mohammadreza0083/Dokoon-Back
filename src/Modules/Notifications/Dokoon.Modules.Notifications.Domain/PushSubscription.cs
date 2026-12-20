// TDD skeleton (E9)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Notifications.Domain;

public sealed class PushSubscription : AggregateRoot<Guid>
{
    public Guid RestaurantId { get; private set; }
    public Guid ManagerUserId { get; private set; }
    public string Channel { get; private set; } = string.Empty;
    public string TokenHash { get; private set; } = string.Empty;
    public string ProtectedToken { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }

    public static PushSubscription Register(Guid restaurantId, Guid managerUserId, string channel, string tokenHash,
        string protectedToken, DateTimeOffset now) => throw new NotImplementedException();
}
