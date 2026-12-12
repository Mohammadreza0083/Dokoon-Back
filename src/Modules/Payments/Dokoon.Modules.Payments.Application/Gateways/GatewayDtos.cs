// TDD skeleton (E8)
namespace Dokoon.Modules.Payments.Application.Gateways;

public static class GatewayAdminPolicy
{
    public const string Manage = "payments.manage";
}

public sealed record GatewayDto(Guid Id, string Kind, bool Enabled, int Priority, bool Configured, bool SupportsRefund);
public sealed record AddGatewayBody(string Kind, int Priority);
public sealed record UpdateGatewayBody(bool? Enabled, int? Priority);
