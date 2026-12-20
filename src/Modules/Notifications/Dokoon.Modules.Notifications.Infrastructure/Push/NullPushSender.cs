using Dokoon.Modules.Notifications.Application.Abstractions;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public sealed class NullPushSender(string channel) : IPushSender
{
    public string Channel => channel;
    public bool Enabled => false;
    public Task<PushOutcome> SendAsync(string token, PushMessage message, CancellationToken ct)
        => throw new InvalidOperationException("Push is disabled for this channel.");
}
