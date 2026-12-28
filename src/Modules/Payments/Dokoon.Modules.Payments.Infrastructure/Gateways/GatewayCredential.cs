using System.Security.Cryptography;
using System.Text;

namespace Dokoon.Modules.Payments.Infrastructure.Gateways;

internal static class GatewayCredential
{
    /// <summary>Keyed by the credential itself: it changes with the credential or endpoint and reveals neither.</summary>
    public static string? Fingerprint(string kind, Uri baseUrl, string? credential)
        => credential is null
            ? null
            : Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(credential),
                Encoding.UTF8.GetBytes($"dokoon-gateway-test|{kind}|{baseUrl.AbsoluteUri}")));
}
