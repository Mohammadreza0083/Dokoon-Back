namespace Dokoon.Modules.Payments.Application.Gateways;

public static class GatewayAdminPolicy
{
    public const string Manage = "payments.manage";

    /// <summary>Audit actions of every admin change; the subject is the gateway id.</summary>

    public static string AuditCode(GatewayAction action) => action switch
    {
        GatewayAction.TestPassed => "payments.gateway.test-passed",
        GatewayAction.TestFailed => "payments.gateway.test-failed",
        GatewayAction.Activate => "payments.gateway.activated",
        GatewayAction.Deactivate => "payments.gateway.deactivated",
        GatewayAction.MakeDefault => "payments.gateway.made-default",
        GatewayAction.Archive => "payments.gateway.archived",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown gateway action."),
    };
}
