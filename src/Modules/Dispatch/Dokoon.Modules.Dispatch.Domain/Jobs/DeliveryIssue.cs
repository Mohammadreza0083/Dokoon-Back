// TDD skeleton (E7)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Domain.Jobs;


public sealed class DeliveryIssue : Entity<Guid>
{
    private DeliveryIssue() { }

    public Guid JobId { get; private set; }
    public Guid CourierUserId { get; private set; }
    public string Kind { get; private set; } = null!;
    public string? Reason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
