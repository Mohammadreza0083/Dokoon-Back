using System.Text.Json.Serialization;

namespace Dokoon.Modules.Notifications.Application.Abstractions;

public sealed record PushMessage(string Title, string Body, string? TargetScreen, Guid? TargetId, Guid NotificationId)
{
    [JsonIgnore]
    public bool HighUrgency { get; init; }
}

public enum PushOutcome { Sent, TokenGone, TransientFailure }

public interface IPushSender
{
    string Channel { get; }
    bool Enabled { get; }
    Task<PushOutcome> SendAsync(string token, PushMessage message, CancellationToken ct);
}
