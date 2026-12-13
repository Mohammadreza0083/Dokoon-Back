using Dokoon.Modules.Payments.Application.Payments;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Payments.Infrastructure;

/// <summary>Exposes the validated payment options to the application layer.</summary>
public sealed class PaymentSettings(IOptions<PaymentsOptions> options) : IPaymentSettings
{
    public string? CallbackBaseUrl => options.Value.CallbackBaseUrl;

    public string? ReturnUrl => options.Value.ReturnUrl;

    public int MaxAttemptsPerOrder => options.Value.MaxAttemptsPerOrder;
}
