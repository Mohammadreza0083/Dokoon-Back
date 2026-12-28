namespace Dokoon.Modules.Payments.Application.Gateways;

public static class GatewayAdminPolicy
{
    public const string Manage = "payments.manage";

    /// <summary>Audit actions of every admin change; the subject is the gateway id.</summary>
    public const string Added = "payments.gateway.added";
    public const string Updated = "payments.gateway.updated";
    public const string Deleted = "payments.gateway.deleted";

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

public sealed record GatewayDto(Guid Id, string Kind, bool Enabled, int Priority, bool Configured, bool SupportsRefund);
public sealed record AddGatewayBody(string Kind, int Priority);
public sealed record UpdateGatewayBody(bool? Enabled, int? Priority);
