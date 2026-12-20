using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public sealed class VapidSigner(IOptions<NotificationsOptions> options)
{
    public string AuthorizationHeader(Uri endpoint, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        var settings = options.Value.WebPush;
        var header = Base64Url.EncodeToString("""{"typ":"JWT","alg":"ES256"}"""u8);
        var claims = Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(new
        {
            aud = endpoint.GetLeftPart(UriPartial.Authority),
            exp = now.AddHours(12).ToUnixTimeSeconds(),
            sub = settings.Subject,
        }));
        var unsigned = header + "." + claims;
        using var signer = CreateKey(settings);
        var signature = signer.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return "vapid t=" + unsigned + "." + Base64Url.EncodeToString(signature) + ", k=" + settings.PublicKey;
    }

    internal static ECDsa CreateKey(NotificationWebPushOptions settings)
    {
        var parameters = PushKeyEncoding.DecodePublic(Base64Url.DecodeFromChars(settings.PublicKey));
        parameters.D = Base64Url.DecodeFromChars(settings.PrivateKey);
        try
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(parameters.D.Length, 32);
            return ECDsa.Create(parameters);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(parameters.D);
        }
    }
}
