using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dokoon.Modules.Notifications.Infrastructure;
using Dokoon.Modules.Notifications.Infrastructure.Push;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Tests;

public sealed class VapidSignerTests
{
    [Theory]
    [InlineData("https://push.example.net/send/abc?key=test", "https://push.example.net")]
    [InlineData("https://push.example.net:8443/send/abc", "https://push.example.net:8443")]
    public void Signs_es256_with_the_endpoint_origin_and_twelve_hour_expiry(string endpoint, string origin)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var keyPair = key.ExportParameters(includePrivateParameters: true);
        var publicKey = Base64Url.EncodeToString([4, .. keyPair.Q.X!, .. keyPair.Q.Y!]);
        const string subject = "mailto:push@example.net";
        var signer = new VapidSigner(Options.Create(new NotificationsOptions
        {
            WebPush = new()
            {
                Subject = subject,
                PrivateKey = Base64Url.EncodeToString(keyPair.D!),
                PublicKey = publicKey,
            },
        }));
        var now = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

        var header = signer.AuthorizationHeader(new Uri(endpoint), now);

        header.ShouldStartWith("vapid ");
        var parameters = header["vapid ".Length..].Split(',', StringSplitOptions.TrimEntries)
            .Select(parameter => parameter.Split('=', 2))
            .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.Ordinal);
        parameters["k"].ShouldBe(publicKey);
        var jwt = parameters["t"].Split('.');
        jwt.Length.ShouldBe(3);
        using var jwtHeader = JsonDocument.Parse(Base64Url.DecodeFromChars(jwt[0]));
        jwtHeader.RootElement.GetProperty("alg").GetString().ShouldBe("ES256");
        using var claims = JsonDocument.Parse(Base64Url.DecodeFromChars(jwt[1]));
        claims.RootElement.GetProperty("aud").GetString().ShouldBe(origin);
        claims.RootElement.GetProperty("exp").GetInt64().ShouldBe(now.AddHours(12).ToUnixTimeSeconds());
        claims.RootElement.GetProperty("sub").GetString().ShouldBe(subject);
        using var verifier = ECDsa.Create(new ECParameters { Curve = keyPair.Curve, Q = keyPair.Q });
        verifier.VerifyData(Encoding.ASCII.GetBytes(jwt[0] + "." + jwt[1]), Base64Url.DecodeFromChars(jwt[2]),
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation).ShouldBeTrue();
    }
}
