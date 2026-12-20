using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Notifications.Domain;

namespace Dokoon.Modules.Notifications.Application.Inbox;

public interface INotificationInbox
{
    Task<IReadOnlyList<Notification>> ListAsync(string audience, Guid recipientId, CursorPosition? cursor, int limit, CancellationToken ct);

    Task MarkReadAsync(string audience, Guid recipientId, IReadOnlyList<Guid>? ids, DateTimeOffset now, CancellationToken ct);
}
