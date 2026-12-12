// TDD skeleton (E7)
namespace Dokoon.Modules.Dispatch.Application.History;


public sealed record CourierHistoryItem(Guid Id, int No, string Rest, string ToArea, long Earn, bool Cash,
    long? CashCollected, string Status, DateTimeOffset At);

public sealed record CourierHistoryPage(IReadOnlyList<CourierHistoryItem> Items, string? NextCursor);
