using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Payments.Infrastructure.Gateways;

/// <summary>
/// Shared transport of the gateway plugins: a bounded timeout, no automatic retry, every network
/// failure becomes a <see cref="Result{T}"/> and nothing about the request body is ever logged.
/// </summary>
internal static partial class GatewayHttp
{
    public static async Task<Result<JsonElement>> PostAsync(HttpClient client, ILogger logger, string path,
        object payload, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(payload);
        try
        {
            using var response = await client.PostAsJsonAsync(path, payload, JsonSerializerOptions.Web, ct);
            if (!response.IsSuccessStatusCode)
            {
                LogStatus(logger, (int)response.StatusCode);
                return PaymentErrors.GatewayError;
            }

            var body = await response.Content.ReadAsStringAsync(ct);
            using var document = JsonDocument.Parse(body);
            return document.RootElement.Clone();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            LogTimeout(logger);
            return PaymentErrors.GatewayError;
        }
        catch (HttpRequestException error)
        {
            LogNetwork(logger, error.HttpRequestError);
            return PaymentErrors.GatewayError;
        }
        catch (JsonException)
        {
            LogInvalidBody(logger);
            return PaymentErrors.GatewayError;
        }
    }

    /// <summary>A string or number field as text, so gateway ids keep their exact digits.</summary>
    public static string? Text(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            }
            : null;

    public static int Int32(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : int.MinValue;

    public static long? Int64(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? number
            : null;

    public static string? BoundedReference(JsonElement element, string name)
        => Text(element, name) is { Length: > 0 and <= 128 } reference ? reference : null;

    public static bool IsAsciiDigits(ReadOnlySpan<char> value)
        => !value.IsEmpty && value.IndexOfAnyExceptInRange('0', '9') < 0;

    public static string? MaskCard(string? card)
    {
        if (card is { Length: 16 } && IsAsciiDigits(card.AsSpan(0, 6))
            && card.AsSpan(6, 6).SequenceEqual("******") && IsAsciiDigits(card.AsSpan(12)))
        {
            return card;
        }

        return card is { Length: >= 12 and <= 19 } && IsAsciiDigits(card)
            ? $"******{card[^4..]}"
            : null;
    }

    [LoggerMessage(EventId = 9201, Level = LogLevel.Warning, Message = "Payment gateway answered HTTP {StatusCode}")]
    private static partial void LogStatus(ILogger logger, int statusCode);

    [LoggerMessage(EventId = 9202, Level = LogLevel.Warning, Message = "Payment gateway call timed out")]
    private static partial void LogTimeout(ILogger logger);

    [LoggerMessage(EventId = 9203, Level = LogLevel.Warning, Message = "Payment gateway call failed ({Reason})")]
    private static partial void LogNetwork(ILogger logger, HttpRequestError reason);

    [LoggerMessage(EventId = 9204, Level = LogLevel.Warning, Message = "Payment gateway answered an invalid body")]
    private static partial void LogInvalidBody(ILogger logger);
}
