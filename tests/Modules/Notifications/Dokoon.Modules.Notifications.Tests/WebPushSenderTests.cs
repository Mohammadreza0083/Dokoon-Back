using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Infrastructure;
using Dokoon.Modules.Notifications.Infrastructure.Push;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Tests;

public sealed class WebPushSenderTests
{
    [Theory]
    [InlineData(HttpStatusCode.Created, PushOutcome.Sent)]
    [InlineData(HttpStatusCode.NotFound, PushOutcome.TokenGone)]
    [InlineData(HttpStatusCode.Gone, PushOutcome.TokenGone)]
    public async Task Posts_encrypted_subscription_content_with_vapid_and_ttl(HttpStatusCode status, PushOutcome expected)
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var key = ecdsa.ExportParameters(includePrivateParameters: true);
        var publicKey = Base64Url.EncodeToString([4, .. key.Q.X!, .. key.Q.Y!]);
        var options = Options.Create(new NotificationsOptions
        {
            WebPush = new()
            {
                Subject = "mailto:push@example.net",
                PublicKey = publicKey,
                PrivateKey = Base64Url.EncodeToString(key.D!),
            },
        });
        using var userAgent = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var userPublic = userAgent.ExportParameters(includePrivateParameters: false).Q;
        const string endpoint = "https://fcm.googleapis.com/push/integration-test";
        var subscription = JsonSerializer.Serialize(new
        {
            endpoint,
            keys = new
            {
                p256dh = Base64Url.EncodeToString([4, .. userPublic.X!, .. userPublic.Y!]),
                auth = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16)),
            },
        });
        using var handler = new StubHttpHandler(status);
        using var client = new HttpClient(handler);
        var sender = new WebPushSender(client, options, new VapidSigner(options), TimeProvider.System,
            NullLogger<WebPushSender>.Instance);
        var message = new PushMessage("New order", "Order is ready to accept", "order", Ids.New(), Ids.New());

        (await sender.SendAsync(subscription, message, TestContext.Current.CancellationToken)).ShouldBe(expected);

        var call = handler.Calls.ShouldHaveSingleItem();
        call.Method.ShouldBe(HttpMethod.Post);
        call.Uri.AbsoluteUri.ShouldBe(endpoint);
        call.Authorization.ShouldNotBeNull();
        call.Authorization.ShouldStartWith("vapid t=");
        call.Authorization.ShouldContain("k=" + publicKey);
        call.ContentEncoding.ShouldBe("aes128gcm");
        call.Headers["TTL"].ShouldBe("86400");
        call.Body.Length.ShouldBeGreaterThan(86);
        System.Text.Encoding.UTF8.GetString(call.Body).ShouldNotContain(message.Body);
    }
}
