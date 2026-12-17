// TDD skeleton (E9)
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public sealed class VapidSigner
{
    public VapidSigner(IOptions<NotificationsOptions> options) => ArgumentNullException.ThrowIfNull(options);

    public string AuthorizationHeader(Uri endpoint, DateTimeOffset now) => throw new NotImplementedException();
}
