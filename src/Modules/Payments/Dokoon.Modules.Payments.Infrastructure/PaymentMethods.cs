using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Application.Payments;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Infrastructure.Gateways;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Payments.Infrastructure;

/// <summary>Online is offered only when at least one enabled gateway has its merchant credential.</summary>
public sealed class PaymentMethods(PaymentsDbContext db, IPaymentGatewayRegistry gateways, IPaymentSettings settings)
    : IPaymentMethods
{
    public async Task<bool> OnlineAvailableAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(settings.CallbackBaseUrl) || string.IsNullOrWhiteSpace(settings.ReturnUrl))
        {
            return false;
        }

        var enabled = await db.GatewaySettings.AsNoTracking()
            .Where(setting => setting.Enabled)
            .Select(setting => setting.Kind)
            .ToArrayAsync(ct);
        return enabled.Any(kind => gateways.Find(kind) is { IsConfigured: true });
    }
}
