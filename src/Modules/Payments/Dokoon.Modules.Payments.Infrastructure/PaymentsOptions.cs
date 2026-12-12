// TDD skeleton (E8)
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed class PaymentsOptions
{
    public int PendingTtlMinutes { get; set; } = 15;
    public int MaxAttemptsPerOrder { get; set; } = 5;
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

public sealed class PaymentsOptionsValidator : IValidateOptions<PaymentsOptions>
{
    public PaymentsOptionsValidator(IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
    }

    public ValidateOptionsResult Validate(string? name, PaymentsOptions options) => throw new NotImplementedException();
}
