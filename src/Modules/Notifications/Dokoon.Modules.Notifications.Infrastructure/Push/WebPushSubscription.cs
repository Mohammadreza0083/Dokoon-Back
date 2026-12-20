using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

internal sealed record WebPushSubscription(Uri Endpoint, byte[] PublicKey, byte[] AuthSecret)
{
    private static readonly List<string> DefaultHosts =
    [
        "fcm.googleapis.com", "updates.push.services.mozilla.com", "*.notify.windows.com", "web.push.apple.com",
    ];

    public override string ToString() => nameof(WebPushSubscription);

    internal string ToCanonicalToken() => JsonSerializer.Serialize(new
    {
        endpoint = Endpoint.AbsoluteUri,
        keys = new
        {
            p256dh = Base64Url.EncodeToString(PublicKey),
            auth = Base64Url.EncodeToString(AuthSecret),
        },
    });

    internal static WebPushSubscription? Parse(string token, NotificationWebPushOptions options)
    {
        if (token.Length is 0 or > 4096)
        {
            return null;
        }

        var allowedHosts = options.AllowedHosts.Count == 0 ? DefaultHosts : options.AllowedHosts;
        try
        {
            using var document = JsonDocument.Parse(token, new JsonDocumentOptions { MaxDepth = 4 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !TryGetString(root, "endpoint", out var endpoint)
                || !Uri.TryCreate(endpoint, UriKind.Absolute, out var url)
                || url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort || url.UserInfo.Length != 0
                || url.Fragment.Length != 0 || url.HostNameType != UriHostNameType.Dns
                || !allowedHosts.Exists(host => MatchesHost(host, url.IdnHost))
                || !root.TryGetProperty("keys", out var keys) || keys.ValueKind != JsonValueKind.Object
                || !TryGetString(keys, "p256dh", out var publicValue) || !TryGetString(keys, "auth", out var authValue))
            {
                return null;
            }

            var publicKey = Base64Url.DecodeFromChars(publicValue);
            var auth = Base64Url.DecodeFromChars(authValue);
            if (auth.Length != 16)
            {
                return null;
            }

            using var publicCurve = ECDiffieHellman.Create(PushKeyEncoding.DecodePublic(publicKey));
            return new WebPushSubscription(url, publicKey, auth);
        }
        catch (Exception error) when (error is JsonException or FormatException or CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    internal static bool ValidHostPattern(string host)
    {
        var name = host.StartsWith("*.", StringComparison.Ordinal) ? host[2..] : host;
        return name.Contains('.', StringComparison.Ordinal) && !name.EndsWith('.')
            && Uri.CheckHostName(name) == UriHostNameType.Dns;
    }

    private static bool MatchesHost(string pattern, string host) => pattern.StartsWith("*.", StringComparison.Ordinal)
        ? host.Length > pattern.Length - 1 && host.EndsWith(pattern[1..], StringComparison.OrdinalIgnoreCase)
        : string.Equals(host, pattern, StringComparison.OrdinalIgnoreCase);

    private static bool TryGetString(JsonElement parent, string name, out string value)
    {
        if (parent.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String)
        {
            value = property.GetString()!;
            return true;
        }

        value = string.Empty;
        return false;
    }
}
