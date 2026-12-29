using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed class PaymentsOptions
{
    public int PendingTtlMinutes { get; set; } = 15;
    public int MaxAttemptsPerOrder { get; set; } = 5;
    public int MaxDebtAttempts { get; set; } = 5;
    public int DebtAttemptWindowMinutes { get; set; } = 15;
    public int DebtPendingTtlMinutes { get; set; } = 15;
    public string? DebtWebReturnUrl { get; set; }
    public string? DebtAndroidReturnUrl { get; set; }
    public string? CallbackBaseUrl { get; set; }
    public string? ReturnUrl { get; set; }
    public string[] AllowedReturnUrls { get; set; } = [];
    public TimeOnly ReconcileAtLocal { get; set; } = new(3, 30);
    public PaymentGatewaysOptions Gateways { get; set; } = new();
}

public sealed class PaymentGatewaysOptions
{
    public ZibalOptions Zibal { get; set; } = new();
    public ZarinpalOptions Zarinpal { get; set; } = new();
}

public sealed class ZibalOptions
{
    public Uri BaseUrl { get; set; } = new("https://gateway.zibal.ir");
    public string? Merchant { get; set; }
}

public sealed class ZarinpalOptions
{
    public Uri BaseUrl { get; set; } = new("https://payment.zarinpal.com");
    public string? MerchantId { get; set; }
}

/// <summary>
/// Fails startup on a payment setting that cannot work. The public URLs are validated when they
/// are present: a host without any payment configuration still runs cash-only.
/// </summary>
public sealed class PaymentsOptionsValidator : IValidateOptions<PaymentsOptions>
{
    public const int MinPendingTtlMinutes = 5;
    public const int MaxPendingTtlMinutes = 60;
    public const int MinAttempts = 1;
    public const int MaxAttempts = 10;

    private readonly IHostEnvironment _environment;

    public PaymentsOptionsValidator(IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        _environment = environment;
    }

    public ValidateOptionsResult Validate(string? name, PaymentsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (options.PendingTtlMinutes is < MinPendingTtlMinutes or > MaxPendingTtlMinutes)
        {
            failures.Add($"Payments:PendingTtlMinutes must be between {MinPendingTtlMinutes} and {MaxPendingTtlMinutes}.");
        }

        if (options.MaxAttemptsPerOrder is < MinAttempts or > MaxAttempts)
        {
            failures.Add($"Payments:MaxAttemptsPerOrder must be between {MinAttempts} and {MaxAttempts}.");
        }

        if (options.MaxDebtAttempts is < MinAttempts or > MaxAttempts)
        {
            failures.Add($"Payments:MaxDebtAttempts must be between {MinAttempts} and {MaxAttempts}.");
        }
        if (options.DebtAttemptWindowMinutes is < MinPendingTtlMinutes or > MaxPendingTtlMinutes
            || options.DebtPendingTtlMinutes is < MinPendingTtlMinutes or > MaxPendingTtlMinutes)
        {
            failures.Add($"Payments debt window and TTL must be between {MinPendingTtlMinutes} and {MaxPendingTtlMinutes} minutes.");
        }

        foreach (var (url, scheme) in new[] { (options.DebtWebReturnUrl, Uri.UriSchemeHttps),
                     (options.DebtAndroidReturnUrl, "ir.loghmechiapp.restaurant") })
        {
            if (!string.IsNullOrWhiteSpace(url) &&
                (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != scheme
                    || !options.AllowedReturnUrls.Contains(url, StringComparer.Ordinal)))
            {
                failures.Add("Payments debt return URL must have the expected scheme and be allow-listed.");
            }
        }

        var httpAllowed = _environment.IsDevelopment();
        if (!string.IsNullOrWhiteSpace(options.CallbackBaseUrl)
            && !IsAbsoluteHttp(options.CallbackBaseUrl, httpAllowed))
        {
            failures.Add("Payments:CallbackBaseUrl must be an absolute https URL (http is allowed only in Development).");
        }

        if (!string.IsNullOrWhiteSpace(options.ReturnUrl))
        {
            if (!IsReturnUrl(options.ReturnUrl))
            {
                failures.Add("Payments:ReturnUrl must be an absolute https URL or use the scheme of one of the apps.");
            }
            else if (!options.AllowedReturnUrls.Contains(options.ReturnUrl, StringComparer.Ordinal))
            {
                failures.Add("Payments:ReturnUrl must be one of Payments:AllowedReturnUrls.");
            }
        }

        if (!IsAbsoluteHttps(options.Gateways.Zibal.BaseUrl))
        {
            failures.Add("Payments:Gateways:Zibal:BaseUrl must be an absolute https URL.");
        }

        if (!IsAbsoluteHttps(options.Gateways.Zarinpal.BaseUrl))
        {
            failures.Add("Payments:Gateways:Zarinpal:BaseUrl must be an absolute https URL.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsAbsoluteHttp(string value, bool httpAllowed)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
           && (uri.Scheme == Uri.UriSchemeHttps || (httpAllowed && uri.Scheme == Uri.UriSchemeHttp));

    /// <summary>Each Android app registers its own application id as its link scheme.</summary>
    private static readonly string[] AppSchemes =
        ["ir.loghmechiapp.customer", "ir.loghmechiapp.restaurant", "ir.loghmechiapp.courier"];

    private static bool IsReturnUrl(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
           && (uri.Scheme == Uri.UriSchemeHttps || AppSchemes.Contains(uri.Scheme, StringComparer.Ordinal));

    private static bool IsAbsoluteHttps(Uri? uri)
        => uri is { IsAbsoluteUri: true } && uri.Scheme == Uri.UriSchemeHttps;
}
