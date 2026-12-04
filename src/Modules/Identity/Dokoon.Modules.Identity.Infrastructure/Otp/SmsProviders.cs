// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>Section "Identity:Kavenegar". The key comes only from the environment (Identity__Kavenegar__ApiKey).</summary>
public sealed class KavenegarOptions
{
    public string BaseUrl { get; set; } = "https://api.kavenegar.com";
    public string? ApiKey { get; set; }

    /// <summary>Name of the verify template registered in the Kavenegar panel; the code fills its %token%.</summary>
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
}

/// <summary>
/// A provider refused or failed to send. The message names the provider and status only: never the phone,
/// the code or the key. Thrown so the outbox counts an attempt and retries later.
/// </summary>
public sealed class SmsDeliveryException : Exception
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
public sealed class KavenegarSmsSender(HttpClient http, KavenegarOptions options) : ISmsSender
{
    public const string Name = "Kavenegar";

    public Task SendOtpAsync(PhoneNumber phone, string code, CancellationToken ct) => throw new NotImplementedException();
}

/// <summary>
/// sms.ir verify: POST {BaseUrl}/v1/send/verify with header X-API-KEY and JSON
/// {"mobile","templateId","parameters":[{"name","value"}]}. Success is HTTP 200 with status 1.
/// Verify the details against the official docs.
/// </summary>
public sealed class SmsIrSmsSender(HttpClient http, SmsIrOptions options) : ISmsSender
{
    public const string Name = "SmsIr";

    public Task SendOtpAsync(PhoneNumber phone, string code, CancellationToken ct) => throw new NotImplementedException();
}

/// <summary>
/// Tries the primary, then the secondary on <see cref="SmsDeliveryException"/> or a transport failure. Logs
/// which provider failed (never the phone or the code). Cancellation is never swallowed. Both failing rethrows.
/// </summary>
public sealed class FallbackSmsSender(ISmsSender primary, ISmsSender secondary, ILogger<FallbackSmsSender> logger) : ISmsSender
{
    public Task SendOtpAsync(PhoneNumber phone, string code, CancellationToken ct) => throw new NotImplementedException();
}
