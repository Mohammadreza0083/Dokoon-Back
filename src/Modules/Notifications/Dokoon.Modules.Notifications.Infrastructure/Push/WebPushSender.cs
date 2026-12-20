using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public sealed partial class WebPushSender(HttpClient client, IOptions<NotificationsOptions> options, VapidSigner signer,
    TimeProvider clock, ILogger<WebPushSender> logger) : IPushSender
{
    public string Channel => "webpush";
    public bool Enabled => !string.IsNullOrWhiteSpace(options.Value.WebPush.Subject);

    public async Task<PushOutcome> SendAsync(string token, PushMessage message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        var subscription = WebPushSubscription.Parse(token, options.Value.WebPush);
        if (subscription is null)
        {
            return PushOutcome.TokenGone;
        }

        try
        {
            using var keys = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var plaintext = JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web);
            var encrypted = WebPushCrypto.Encrypt(plaintext, subscription.PublicKey, subscription.AuthSecret,
                keys, RandomNumberGenerator.GetBytes(16));
            using var request = new HttpRequestMessage(HttpMethod.Post, subscription.Endpoint);
            request.Content = new ByteArrayContent(encrypted);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            request.Content.Headers.ContentEncoding.Add("aes128gcm");
            request.Headers.TryAddWithoutValidation("Authorization", signer.AuthorizationHeader(subscription.Endpoint, clock.GetUtcNow()));
            request.Headers.TryAddWithoutValidation("TTL", "86400");
            if (message.HighUrgency)
            {
                request.Headers.TryAddWithoutValidation("Urgency", "high");
            }

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.IsSuccessStatusCode)
            {
                return PushOutcome.Sent;
            }

            return response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone
                ? PushOutcome.TokenGone : PushOutcome.TransientFailure;
        }
        catch (Exception error) when (!ct.IsCancellationRequested &&
            error is HttpRequestException or OperationCanceledException or CryptographicException or ArgumentOutOfRangeException)
        {
            LogTransportFailure(logger);
            return PushOutcome.TransientFailure;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Web Push request did not complete.")]
    private static partial void LogTransportFailure(ILogger logger);
}
