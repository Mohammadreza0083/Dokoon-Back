// TDD skeleton (E9)
using Dokoon.Modules.Notifications.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public sealed class WebPushSender : IPushSender
{
    public WebPushSender(HttpClient client, IOptions<NotificationsOptions> options, VapidSigner signer,
        TimeProvider clock, ILogger<WebPushSender> logger)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(logger);
    }

    public string Channel => "webpush";
    public bool Enabled => throw new NotImplementedException();
    public Task<PushOutcome> SendAsync(string token, PushMessage message, CancellationToken ct)
        => throw new NotImplementedException();
}
