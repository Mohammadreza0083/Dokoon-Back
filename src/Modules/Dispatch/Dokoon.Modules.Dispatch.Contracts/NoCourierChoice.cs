using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Contracts;

public sealed record NoCourierChoiceDecision(Guid Id, Guid OrderId, string Choice, DateTimeOffset At);

public sealed record NoCourierChoiceClaimed(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, string Choice)
    : IDomainEvent;

public interface INoCourierChoiceLedger
{
    Task<Result<NoCourierChoiceDecision>> ClaimAsync(Guid orderId, string choice, CancellationToken ct);
}
