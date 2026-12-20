namespace Dokoon.Modules.Notifications.Application.Abstractions;

public interface INotificationFactory
{
    Task CreateAsync(string kind, string audience, Guid recipientId, IReadOnlyDictionary<string, string> values,
        string? targetScreen, Guid? targetId, Guid sourceEventId, CancellationToken ct, long? refundAmountToman = null);
}
