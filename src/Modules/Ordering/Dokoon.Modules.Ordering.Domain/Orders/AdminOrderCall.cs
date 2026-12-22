using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Domain.Orders;

public sealed class AdminOrderCall
{
    private AdminOrderCall() { }

    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid ActorId { get; private set; }
    public DateTimeOffset At { get; private set; }
    public string Party { get; private set; } = string.Empty;
    public string Outcome { get; private set; } = string.Empty;
    public string Note { get; private set; } = string.Empty;

    public static AdminOrderCall Record(Guid orderId, Guid actorId, DateTimeOffset at, string party, string outcome, string note)
        => new()
        {
            Id = Ids.New(),
            OrderId = orderId,
            ActorId = actorId,
            At = at,
            Party = party,
            Outcome = outcome,
            Note = note,
        };
}
