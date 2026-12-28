using Dokoon.Modules.Payments.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Domain.Gateways;

public static class GatewayKinds
{
    public const string Zibal = "zibal";
    public const string Zarinpal = "zarinpal";
    public static readonly IReadOnlyList<string> All = [Zibal, Zarinpal];
}

/// <summary>
/// B-42 admin control of a gateway plugin: the kind is fixed at creation, the admin only flips
/// the switch and the order. A gateway can be enabled only when its merchant credential is present.
/// </summary>
public sealed class PaymentGatewaySetting : AggregateRoot<Guid>
{
    public const int MinPriority = 0;
    public const int MaxPriority = 100;

    public static readonly Error PriorityInvalid = new(
        "PRIORITY_INVALID", $"The priority must be between {MinPriority} and {MaxPriority}.", ErrorKind.Validation);
    public static readonly Error ConnectionTestRequired = new(
        "NOT_TESTED", "The gateway requires a successful connection test before activation.", ErrorKind.Conflict);

    private PaymentGatewaySetting()
    {
    }

    public string Kind { get; private set; } = string.Empty;
    public bool Enabled { get; private set; }
    public int Priority { get; private set; }
    public string? DisplayName { get; private set; }
    public decimal? FeePercent { get; private set; }
    public bool RequiresConnectionTest { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<PaymentGatewaySetting> Add(string kind, int priority, DateTimeOffset now)
    {
        if (!GatewayKinds.All.Contains(kind, StringComparer.Ordinal))
        {
            return PaymentErrors.GatewayKindUnknown;
        }

        if (priority is < MinPriority or > MaxPriority)
        {
            return PriorityInvalid;
        }

        return new PaymentGatewaySetting
        {
            Id = Ids.New(),
            Kind = kind,
            Enabled = false,
            Priority = priority,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public Result Enable(bool isConfigured, DateTimeOffset now)
    {
        if (RequiresConnectionTest)
        {
            return ConnectionTestRequired;
        }

        if (!isConfigured)
        {
            return PaymentErrors.GatewayNotConfigured;
        }

        Enabled = true;
        UpdatedAt = now;
        return Result.Success();
    }

    public void Disable(DateTimeOffset now)
    {
        Enabled = false;
        UpdatedAt = now;
    }

    public static Result<PaymentGatewaySetting> RegisterDraft(string kind, string name, decimal feePercent, DateTimeOffset now)
    {
        var result = Add(kind, MaxPriority, now);
        if (result.IsFailure) return result.Error;
        var setting = result.Value;
        setting.RequiresConnectionTest = true;
        setting.EditPresentation(name, feePercent, now);
        return setting;
    }

    public void EditPresentation(string name, decimal feePercent, DateTimeOffset now)
    {
        DisplayName = name;
        FeePercent = feePercent;
        UpdatedAt = now;
    }

    public Result SetPriority(int priority)
    {
        if (priority is < MinPriority or > MaxPriority)
        {
            return PriorityInvalid;
        }

        Priority = priority;
        return Result.Success();
    }
}
