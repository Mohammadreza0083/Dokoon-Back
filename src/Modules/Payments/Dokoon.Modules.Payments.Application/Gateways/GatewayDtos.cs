namespace Dokoon.Modules.Payments.Application.Gateways;

public static class GatewayAdminPolicy
{
    public const string Manage = "payments.manage";

    /// <summary>Audit actions of every admin change; the subject is the gateway id.</summary>
    public const string Added = "payments.gateway.added";
    public const string Updated = "payments.gateway.updated";
    public const string Deleted = "payments.gateway.deleted";
}

public sealed record GatewayDto(Guid Id, string Kind, bool Enabled, int Priority, bool Configured, bool SupportsRefund);
public sealed record AddGatewayBody(string Kind, int Priority);
public sealed record UpdateGatewayBody(bool? Enabled, int? Priority);
