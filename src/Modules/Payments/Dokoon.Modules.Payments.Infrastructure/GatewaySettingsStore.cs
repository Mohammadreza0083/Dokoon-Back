using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Payments.Infrastructure;

/// <summary>Admin gateway settings on the Payments schema; the command transaction commits the changes.</summary>
public sealed class GatewaySettingsStore(PaymentsDbContext db) : IGatewaySettingsStore
{
    public async Task<IReadOnlyList<PaymentGatewaySetting>> ListAsync(CancellationToken ct)
        => await db.GatewaySettings.AsNoTracking()
            .Where(setting => setting.ArchivedAt == null)
            .OrderByDescending(setting => setting.IsDefault)
            .ThenBy(setting => setting.Priority)
            .ThenBy(setting => setting.Kind)
            .ToArrayAsync(ct);

    public Task<PaymentGatewaySetting?> FindAsync(Guid id, CancellationToken ct)
        => db.GatewaySettings.SingleOrDefaultAsync(setting => setting.Id == id && setting.ArchivedAt == null, ct);

    public Task<PaymentGatewaySetting?> FindArchivedAsync(string kind, CancellationToken ct)
        => db.GatewaySettings.SingleOrDefaultAsync(setting => setting.Kind == kind && setting.ArchivedAt != null, ct);

    public Task<bool> KindExistsAsync(string kind, CancellationToken ct)
        => db.GatewaySettings.AnyAsync(setting => setting.Kind == kind, ct);

    public void Add(PaymentGatewaySetting setting) => db.GatewaySettings.Add(setting);

    public void Remove(PaymentGatewaySetting setting) => db.GatewaySettings.Remove(setting);
}
