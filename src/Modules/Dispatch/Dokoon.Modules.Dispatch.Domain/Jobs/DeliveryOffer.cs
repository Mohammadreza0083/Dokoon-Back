// TDD skeleton (E7)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Domain.Jobs;


public enum OfferStatus { Pending, Accepted, Rejected, Expired, Revoked }

public sealed class DeliveryOffer : Entity<Guid>
{
    private DeliveryOffer() { }

    public Guid JobId { get; private set; }
    public Guid CourierUserId { get; private set; }
    public int Wave { get; private set; }
    public OfferStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? WithdrawnAt { get; private set; }
}
