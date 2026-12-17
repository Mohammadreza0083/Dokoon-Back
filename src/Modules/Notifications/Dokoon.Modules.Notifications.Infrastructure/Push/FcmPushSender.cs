// TDD skeleton (E9)
using Dokoon.Modules.Notifications.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public sealed class FcmPushSender : IPushSender
{
    public FcmPushSender(HttpClient client, IOptions<NotificationsOptions> options,
        FcmAccessTokenProvider accessTokens, ILogger<FcmPushSender> logger)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(accessTokens);
        ArgumentNullException.ThrowIfNull(logger);
    }

    public string Channel => "fcm";
    public bool Enabled => throw new NotImplementedException();
    public Task<PushOutcome> SendAsync(string token, PushMessage message, CancellationToken ct)
        => throw new NotImplementedException();
}
