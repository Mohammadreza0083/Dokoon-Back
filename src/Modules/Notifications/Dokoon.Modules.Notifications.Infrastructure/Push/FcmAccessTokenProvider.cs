// TDD skeleton (E9)
namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public sealed class FcmAccessTokenProvider
{
    public FcmAccessTokenProvider(TimeProvider clock,
        Func<CancellationToken, Task<(string Token, DateTimeOffset ExpiresAt)>> fetch)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(fetch);
    }

    public Task<string> GetAsync(CancellationToken ct) => throw new NotImplementedException();
}
