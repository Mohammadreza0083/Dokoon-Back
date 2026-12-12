// TDD skeleton (E8)
namespace Dokoon.Modules.Payments.Domain.Gateways;

public sealed record GatewayVerification(bool Paid, long AmountRial, string? RefNumber, string? CardMask);
