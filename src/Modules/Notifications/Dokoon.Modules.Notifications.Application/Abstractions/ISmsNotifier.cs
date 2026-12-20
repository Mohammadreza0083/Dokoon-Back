using Dokoon.Modules.Notifications.Domain;

namespace Dokoon.Modules.Notifications.Application.Abstractions;

public interface ISmsNotifier
{
    Task<SmsTarget?> ResolveAsync(Notification notification, CancellationToken ct);
    Task<PushOutcome> SendAsync(SmsTarget target, CancellationToken ct);
}

public sealed record SmsTarget(string Hash, string Phone, string Template, IReadOnlyList<string> Tokens)
{
    public override string ToString() => nameof(SmsTarget);
}
