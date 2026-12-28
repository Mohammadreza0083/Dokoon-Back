using Dokoon.Modules.Payments.Domain.Gateways;

namespace Dokoon.Modules.Payments.Application.Gateways;

/// <summary>The gateway settings the admin manages; the implementation owns the Payments schema access.</summary>
public interface IGatewaySettingsStore
{
    Task<IReadOnlyList<PaymentGatewaySetting>> ListAsync(CancellationToken ct);

    Task<PaymentGatewaySetting?> FindAsync(Guid id, CancellationToken ct);

    Task<PaymentGatewaySetting?> FindArchivedAsync(string kind, CancellationToken ct);

    /// <summary>True for an archived gateway too: only the tested flow may bring it back.</summary>
    Task<bool> KindExistsAsync(string kind, CancellationToken ct);

    void Add(PaymentGatewaySetting setting);
}
