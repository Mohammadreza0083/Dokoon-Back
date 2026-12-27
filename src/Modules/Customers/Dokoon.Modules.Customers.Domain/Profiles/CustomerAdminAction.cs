using Dokoon.SharedKernel;

namespace Dokoon.Modules.Customers.Domain.Profiles;

/// <summary>Audits a customer restriction or deletion request in the same transaction as the customer write.</summary>
public sealed class CustomerAdminAction : Entity<Guid>
{
    public const string Block = "CUSTOMER_ORDER_BLOCKED";
    public const string Unblock = "CUSTOMER_ORDER_UNBLOCKED";
    public const string RequestDeletion = "CUSTOMER_DELETION_REQUESTED";

    private CustomerAdminAction() { }

    public Guid CustomerId { get; private set; }
    public Guid ActorId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string Reason { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; private set; }
    public bool? PreviouslyBlocked { get; private set; }
    public DateTimeOffset? BlockedUntil { get; private set; }

    public static CustomerAdminAction Record(Guid customerId, Guid actorId, string action, string reason, DateTimeOffset now,
        bool? previouslyBlocked = null, DateTimeOffset? blockedUntil = null)
        => new()
        {
            Id = Ids.New(),
            CustomerId = customerId,
            ActorId = actorId,
            Action = action,
            Reason = reason,
            OccurredAt = now,
            PreviouslyBlocked = previouslyBlocked,
            BlockedUntil = blockedUntil,
        };
}
