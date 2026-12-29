using Dokoon.Modules.Payments.Application.Payments;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Payments.Infrastructure;

/// <summary>Exposes the validated payment options to the application layer.</summary>
public sealed class PaymentSettings(IOptions<PaymentsOptions> options) : IPaymentSettings
{
    public string? CallbackBaseUrl => options.Value.CallbackBaseUrl;

    public string? ReturnUrl => options.Value.ReturnUrl;

    public int MaxAttemptsPerOrder => options.Value.MaxAttemptsPerOrder;
    public int MaxDebtAttempts => options.Value.MaxDebtAttempts;
    public int DebtAttemptWindowMinutes => options.Value.DebtAttemptWindowMinutes;
    public int DebtPendingTtlMinutes => options.Value.DebtPendingTtlMinutes;

    public string? DebtReturnUrl(string returnApp)
    {
        var url = returnApp switch
        {
            "restaurant-web" => options.Value.DebtWebReturnUrl,
            "restaurant-android" => options.Value.DebtAndroidReturnUrl,
            _ => null
        };
        return !string.IsNullOrWhiteSpace(url) && options.Value.AllowedReturnUrls.Contains(url, StringComparer.Ordinal)
            ? url : null;
    }
}
