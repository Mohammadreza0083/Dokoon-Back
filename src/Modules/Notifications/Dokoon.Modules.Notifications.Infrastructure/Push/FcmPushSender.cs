using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Google.Apis.Auth.OAuth2.Responses;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public sealed partial class FcmPushSender(HttpClient client, IOptions<NotificationsOptions> options,
    FcmAccessTokenProvider accessTokens, ILogger<FcmPushSender> logger) : IPushSender
{
    public string Channel => "fcm";
    public bool Enabled => !string.IsNullOrWhiteSpace(options.Value.Fcm.ProjectId);

    public async Task<PushOutcome> SendAsync(string token, PushMessage message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        var settings = options.Value.Fcm;
        var endpoint = new Uri($"{settings.BaseUrl.TrimEnd('/')}/v1/projects/{Uri.EscapeDataString(settings.ProjectId!)}/messages:send");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await accessTokens.GetAsync(deadline.Token));
            request.Content = JsonContent.Create(new
            {
                message = new
                {
                    token,
                    notification = new { title = message.Title, body = message.Body },
                    data = new
                    {
                        notificationId = message.NotificationId.ToString("D"),
                        screen = message.TargetScreen ?? "",
                        id = message.TargetId?.ToString("D") ?? ""
                    },
                    android = new { priority = "high" },
                },
            });
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (response.IsSuccessStatusCode)
            {
                return PushOutcome.Sent;
            }

            return response.StatusCode == HttpStatusCode.NotFound
                || await HasInvalidTokenAsync(response, deadline.Token)
                ? PushOutcome.TokenGone
                : PushOutcome.TransientFailure;
        }
        catch (Exception error) when (!ct.IsCancellationRequested &&
            error is HttpRequestException or IOException or OperationCanceledException or TokenResponseException or InvalidOperationException)
        {
            LogTransportFailure(logger);
            return PushOutcome.TransientFailure;
        }
    }

    private static async Task<bool> HasInvalidTokenAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode != HttpStatusCode.BadRequest)
        {
            return false;
        }

        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(ct);
            var data = new byte[8193];
            var count = await stream.ReadAtLeastAsync(data, data.Length, false, ct);
            if (count == data.Length)
            {
                return false;
            }

            using var problem = JsonDocument.Parse(data.AsMemory(0, count));
            return problem.RootElement.ValueKind == JsonValueKind.Object
                && problem.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.Object
                && error.TryGetProperty("details", out var details)
                && details.ValueKind == JsonValueKind.Array
                && details.EnumerateArray().Any(detail =>
                    detail.ValueKind == JsonValueKind.Object
                    && detail.TryGetProperty("@type", out var type)
                    && type.ValueKind == JsonValueKind.String
                    && type.GetString() == "type.googleapis.com/google.firebase.fcm.v1.FcmError"
                    && detail.TryGetProperty("errorCode", out var code)
                    && code.ValueKind == JsonValueKind.String
                    && code.GetString() is "INVALID_ARGUMENT" or "UNREGISTERED");
        }
        catch (JsonException)
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "FCM request did not complete.")]
    private static partial void LogTransportFailure(ILogger logger);
}
