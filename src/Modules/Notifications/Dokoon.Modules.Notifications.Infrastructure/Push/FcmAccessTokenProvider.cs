using Google.Apis.Auth.OAuth2;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public sealed class FcmAccessTokenProvider(TimeProvider clock,
    Func<CancellationToken, Task<(string Token, DateTimeOffset ExpiresAt)>> fetch) : IDisposable
{
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private (string Token, DateTimeOffset ExpiresAt)? _cached;

    public async Task<string> GetAsync(CancellationToken ct)
    {
        await _refresh.WaitAsync(ct);
        try
        {
            if (_cached is { } token && token.ExpiresAt - clock.GetUtcNow() > TimeSpan.FromMinutes(5))
            {
                return token.Token;
            }

            var fresh = await fetch(ct);
            _cached = fresh;
            return fresh.Token;
        }
        finally
        {
            _refresh.Release();
        }
    }

    public static FcmAccessTokenProvider FromSettings(TimeProvider clock, NotificationFcmOptions settings)
    {
        var credential = CreateCredential(settings);
        return new FcmAccessTokenProvider(clock, async ct =>
        {
            var now = clock.GetUtcNow();
            if (!await credential.RequestAccessTokenAsync(ct))
            {
                throw new InvalidOperationException("FCM authorization failed.");
            }

            return (credential.Token.AccessToken, now.AddSeconds(credential.Token.ExpiresInSeconds ?? 0));
        });
    }

    internal static ServiceAccountCredential CreateCredential(NotificationFcmOptions settings)
        => CredentialFactory.FromJson<ServiceAccountCredential>(settings.ServiceAccountJson!)
            .ToGoogleCredential().CreateScoped("https://www.googleapis.com/auth/firebase.messaging")
            .UnderlyingCredential as ServiceAccountCredential
            ?? throw new InvalidOperationException("FCM requires a service account.");

    public void Dispose() => _refresh.Dispose();
}
