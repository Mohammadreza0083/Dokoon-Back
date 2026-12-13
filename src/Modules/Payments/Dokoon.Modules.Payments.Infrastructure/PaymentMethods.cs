using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Infrastructure.Gateways;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Payments.Infrastructure;

/// <summary>Online is offered only when at least one enabled gateway has its merchant credential.</summary>
public sealed class PaymentMethods(PaymentsDbContext db, IPaymentGatewayRegistry gateways) : IPaymentMethods
{
    public async Task<bool> OnlineAvailableAsync(CancellationToken ct)
    {
        var enabled = await db.GatewaySettings.AsNoTracking()
            .Where(setting => setting.Enabled)
            .Select(setting => setting.Kind)
            .ToArrayAsync(ct);
        return enabled.Any(kind => gateways.Find(kind) is { IsConfigured: true });
    }
}
