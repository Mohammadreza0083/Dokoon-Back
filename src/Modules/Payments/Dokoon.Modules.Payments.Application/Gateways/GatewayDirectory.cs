using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Domain.Gateways;

namespace Dokoon.Modules.Payments.Application.Gateways;

/// <summary>
/// What the admin sees of a gateway and which one new payments start with. The rows come in routing order;
/// a default whose credential is gone from the environment yields to the next active gateway.
/// </summary>
internal static class GatewayDirectory
{
    public static bool IsActive(PaymentGatewaySetting row, IPaymentGatewayRegistry gateways)
        => row.Enabled && gateways.Find(row.Kind)?.IsConfigured == true;

    public static Guid? DefaultId(IReadOnlyList<PaymentGatewaySetting> rows, IPaymentGatewayRegistry gateways)
    {
        var active = rows.Where(row => IsActive(row, gateways)).ToArray();
        return (active.FirstOrDefault(row => row.IsDefault) ?? active.FirstOrDefault())?.Id;
    }

    /// <summary>The enabled gateway that may not leave: the default, or the last one that can take payments.</summary>
    public static bool IsProtected(PaymentGatewaySetting row, IReadOnlyList<PaymentGatewaySetting> rows,
        IPaymentGatewayRegistry gateways)
        => row.Enabled && (DefaultId(rows, gateways) == row.Id
            || !rows.Any(other => other.Id != row.Id && IsActive(other, gateways)));

    public static string Status(PaymentGatewaySetting row, IPaymentGatewayRegistry gateways)
        => IsActive(row, gateways) ? "ACTIVE" : row.IsDraft ? "TEST" : "OFF";

    public static BrowserGateway Project(PaymentGatewaySetting row, Guid? defaultId,
        IReadOnlyDictionary<string, BrowserGatewayActivity> activity, IPaymentGatewayRegistry gateways)
    {
        var stats = activity.GetValueOrDefault(row.Kind, BrowserGatewayActivity.Empty);
        var rate = stats.CompletedAttempts == 0 ? (int?)null : (int)(100L * stats.Successes / stats.CompletedAttempts);
        var plugin = gateways.Find(row.Kind);
        return new(row.Id, row.DisplayName ?? Label(row.Kind), row.Kind, Label(row.Kind), Status(row, gateways),
            defaultId == row.Id, row.FeePercent, plugin?.IsConfigured == true ? "****" : string.Empty,
            row.IsTested(plugin?.CredentialFingerprint), InFlight(stats), stats.Pending, rate, stats.LastTxnAt);
    }

    public static int InFlight(BrowserGatewayActivity stats) => stats.Pending + stats.OutstandingRefunds;

    public static string Label(string kind) => kind switch
    {
        GatewayKinds.Zibal => "Zibal",
        GatewayKinds.Zarinpal => "Zarinpal",
        _ => kind,
    };
}
