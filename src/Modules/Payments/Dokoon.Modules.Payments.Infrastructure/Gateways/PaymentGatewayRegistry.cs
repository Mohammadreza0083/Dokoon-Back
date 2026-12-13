using Dokoon.Modules.Payments.Application.Abstractions;

namespace Dokoon.Modules.Payments.Infrastructure.Gateways;

/// <summary>Every registered gateway plugin, keyed by kind; the admin only ever toggles these.</summary>
public sealed class PaymentGatewayRegistry : IPaymentGatewayRegistry
{
    private readonly IReadOnlyDictionary<string, IPaymentGateway> _byKind;

    public PaymentGatewayRegistry(IEnumerable<IPaymentGateway> gateways)
    {
        ArgumentNullException.ThrowIfNull(gateways);
        _byKind = gateways.ToDictionary(gateway => gateway.Kind, StringComparer.Ordinal);
        All = [.. _byKind.Values];
    }

    public IReadOnlyList<IPaymentGateway> All { get; }

    public IPaymentGateway? Find(string kind) => _byKind.GetValueOrDefault(kind);
}
