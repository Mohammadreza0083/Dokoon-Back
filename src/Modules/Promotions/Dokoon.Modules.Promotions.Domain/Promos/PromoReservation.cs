// TDD skeleton (E9)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Promotions.Domain.Promos;

public sealed class PromoReservation : AggregateRoot<Guid>
{
    public Guid PromoId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid OrderId { get; private set; }
    public long Discount { get; private set; }
    public string Status { get; private set; } = "reserved";
    public DateTimeOffset CreatedAt { get; private set; }
}
