using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>Shared settings under "Identity:Sms".</summary>
public sealed class SmsOptions
{
    /// <summary>Optional 11-character Android SMS Retriever hash of the signed application.</summary>
    public string? AndroidAppHash { get; set; }
}

/// <summary>Section "Identity:Kavenegar". The key comes only from the environment (Identity__Kavenegar__ApiKey).</summary>
public sealed class KavenegarOptions
{
    public string BaseUrl { get; set; } = "https://api.kavenegar.com";
    public string? ApiKey { get; set; }

    /// <summary>Name of the verify template registered in the Kavenegar panel; the code fills its %token.</summary>
    public string? Template { get; set; }
}

/// <summary>Section "Identity:SmsIr". The key comes only from the environment (Identity__SmsIr__ApiKey).</summary>
public sealed class SmsIrOptions
{
    public string BaseUrl { get; set; } = "https://api.sms.ir";
    public string? ApiKey { get; set; }

    /// <summary>Id of the verify template in the sms.ir panel.</summary>
    public int? TemplateId { get; set; }

    /// <summary>Template parameter that receives the code (as named in the panel).</summary>
    public string ParameterName { get; set; } = "CODE";

    /// <summary>The second parameter in templates that include an Android SMS Retriever hash.</summary>
    public string AppHashParameterName { get; set; } = "APPHASH";
}

/// <summary>
/// A provider refused or failed to send. The message names the provider and status only: never the phone,
/// the code or the key. Thrown so the outbox counts an attempt and retries later.
/// </summary>
public sealed class SmsDeliveryException : TransactionalSmsException
{
    public SmsDeliveryException() { }

    public SmsDeliveryException(string message) : base(message) { }

    public SmsDeliveryException(string message, Exception inner) : base(message, inner) { }

    public SmsDeliveryException(string provider, int? status)
        : base($"{provider} did not accept the message (status {status?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}).")
    {
        Provider = provider;
        Status = status;
    }

    public string? Provider { get; }
    public int? Status { get; }
}

/// <summary>
/// Kavenegar verify lookup: GET {BaseUrl}/v1/{ApiKey}/verify/lookup.json?receptor=&amp;token=&amp;template=
/// (values URL-encoded). Success is HTTP 200 with return.status 200. The key sits in the URL path, so the
/// client is registered with its HTTP logging removed. Verify the details against the official docs.
/// </summary>
public sealed class KavenegarSmsSender(HttpClient http, KavenegarOptions options, SmsOptions sms) : ISmsSender, ITransactionalSms
{
    public const string Name = "Kavenegar";

    public async Task SendAsync(string phone, string templateId, IReadOnlyList<string> tokens, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var recipient = PhoneNumber.Create(phone);
        if (recipient.IsFailure || tokens.Count > 3 || string.IsNullOrWhiteSpace(templateId))
        {
            throw new SmsDeliveryException(Name, status: null);
        }

        var url = options.BaseUrl.TrimEnd('/') + "/v1/" + Uri.EscapeDataString(options.ApiKey!) + "/verify/lookup.json"
            + "?receptor=" + Uri.EscapeDataString(recipient.Value.Value)
            + "&template=" + Uri.EscapeDataString(templateId);
        string[] names = ["token", "token2", "token3"];
        for (var index = 0; index < tokens.Count; index++)
        {
            url += "&" + names[index] + "=" + Uri.EscapeDataString(tokens[index]);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        await SmsProviderResponse.SendAsync(http, request, Name, 200, "return", ct);
    }

    public async Task SendOtpAsync(PhoneNumber phone, string code, CancellationToken ct)
    {
        var url = options.BaseUrl.TrimEnd('/') + "/v1/" + Uri.EscapeDataString(options.ApiKey!) + "/verify/lookup.json"
            + "?receptor=" + Uri.EscapeDataString(phone.Value) + "&token=" + Uri.EscapeDataString(code)
            + "&template=" + Uri.EscapeDataString(options.Template!);
        if (sms.AndroidAppHash is { Length: > 0 } hash)
        {
            url += "&token2=" + Uri.EscapeDataString(hash);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        await SmsProviderResponse.SendAsync(http, request, Name, 200, "return", ct);
    }
}

/// <summary>
/// sms.ir verify: POST {BaseUrl}/v1/send/verify with header X-API-KEY and JSON
/// {"mobile","templateId","parameters":[{"name","value"}]}. Success is HTTP 200 with status 1.
/// Verify the details against the official docs.
/// </summary>
public sealed class SmsIrSmsSender(HttpClient http, SmsIrOptions options, SmsOptions sms) : ISmsSender, ITransactionalSms
{
    public const string Name = "SmsIr";

    public async Task SendAsync(string phone, string templateId, IReadOnlyList<string> tokens, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var recipient = PhoneNumber.Create(phone);
        if (recipient.IsFailure || !int.TryParse(templateId, NumberStyles.None, CultureInfo.InvariantCulture, out var template)
            || template <= 0 || tokens.Count > 3)
        {
            throw new SmsDeliveryException(Name, status: null);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, options.BaseUrl.TrimEnd('/') + "/v1/send/verify");
        request.Headers.Add("X-API-KEY", options.ApiKey);
        request.Content = JsonContent.Create(new
        {
            mobile = recipient.Value.Value,
            templateId = template,
            parameters = tokens.Select((value, index) => new { name = $"TOKEN{index + 1}", value }).ToArray(),
        });
        await SmsProviderResponse.SendAsync(http, request, Name, 1, null, ct);
    }

    public async Task SendOtpAsync(PhoneNumber phone, string code, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, options.BaseUrl.TrimEnd('/') + "/v1/send/verify");
        request.Headers.Add("X-API-KEY", options.ApiKey);
        var codeParameter = new { name = options.ParameterName, value = code };
        var parameters = sms.AndroidAppHash is { Length: > 0 } hash
            ? new[] { codeParameter, new { name = options.AppHashParameterName, value = hash } }
            : [codeParameter];
        request.Content = JsonContent.Create(new
        {
            mobile = phone.Value,
            templateId = options.TemplateId,
            parameters,
        });
        await SmsProviderResponse.SendAsync(http, request, Name, 1, null, ct);
    }
}

/// <summary>
/// Tries the primary, then the secondary on <see cref="SmsDeliveryException"/> or a transport failure. Logs
/// which provider failed (never the phone or the code). Cancellation is never swallowed. Both failing rethrows.
/// </summary>
public sealed partial class FallbackSmsSender(ISmsSender primary, ISmsSender secondary, ILogger<FallbackSmsSender> logger) : ISmsSender
{
    public async Task SendOtpAsync(PhoneNumber phone, string code, CancellationToken ct)
    {
        try
        {
            await primary.SendOtpAsync(phone, code, ct);
        }
        catch (Exception error) when (error is SmsDeliveryException or HttpRequestException)
        {
            ct.ThrowIfCancellationRequested();
            LogFallback(logger, primary.GetType().Name);
            await secondary.SendOtpAsync(phone, code, ct);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "SMS delivery through {Provider} failed. Trying the fallback.")]
    private static partial void LogFallback(ILogger logger, string provider);
}

internal static class SmsProviderResponse
{
    public static async Task SendAsync(HttpClient http, HttpRequestMessage request, string provider, int success, string? envelope, CancellationToken ct)
    {
        int? httpStatus = null;
        try
        {
            using var response = await http.SendAsync(request, ct);
            httpStatus = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                throw new SmsDeliveryException(provider, httpStatus);
            }

            using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var body = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = body.RootElement;
            if (envelope is not null && !root.TryGetProperty(envelope, out root))
            {
                throw new SmsDeliveryException(provider, httpStatus);
            }

            int? status = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("status", out var value)
                && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var parsed) ? parsed : null;
            if (status != success)
            {
                throw new SmsDeliveryException(provider, status ?? httpStatus);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new SmsDeliveryException(provider, httpStatus);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException or InvalidOperationException)
        {
            throw new SmsDeliveryException(provider, httpStatus);
        }
    }
}
