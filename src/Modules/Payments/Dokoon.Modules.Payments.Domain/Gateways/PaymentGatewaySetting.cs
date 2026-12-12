// TDD skeleton (E8)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Domain.Gateways;

public static class GatewayKinds
{
    public const string Zibal = "zibal";
    public const string Zarinpal = "zarinpal";
    public static readonly IReadOnlyList<string> All = [Zibal, Zarinpal];
}

public sealed class PaymentGatewaySetting : AggregateRoot<Guid>
{
    public string Kind { get; private set; } = string.Empty;
    public bool Enabled { get; private set; }
    public int Priority { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<PaymentGatewaySetting> Add(string kind, int priority, DateTimeOffset now) => throw new NotImplementedException();

    public Result Enable(bool isConfigured, DateTimeOffset now) => throw new NotImplementedException();

    public void Disable(DateTimeOffset now) => throw new NotImplementedException();

    public Result SetPriority(int priority) => throw new NotImplementedException();
}
