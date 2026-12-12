using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Domain.Jobs;

public sealed class DeliveryIssue : Entity<Guid>
{
    public const string Issue = "issue";
    public const string Unreachable = "unreachable";

    private DeliveryIssue() { }

    internal DeliveryIssue(Guid jobId, Guid courierUserId, string kind, string? reason, DateTimeOffset now)
    {
        Id = Ids.New();
        JobId = jobId;
        CourierUserId = courierUserId;
        Kind = kind;
        Reason = reason;
        CreatedAt = now;
    }

    public Guid JobId { get; private set; }
    public Guid CourierUserId { get; private set; }
    public string Kind { get; private set; } = null!;
    public string? Reason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
