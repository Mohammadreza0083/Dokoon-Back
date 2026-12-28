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
    public static readonly Error LastDefault = new(
        "LAST_DEFAULT", "One active default gateway must always remain.", ErrorKind.Conflict);
    public static readonly Error NotActive = new(
        "NOT_ACTIVE", "Only an active gateway can be the default.", ErrorKind.Conflict);
    public static readonly Error ArchiveRequired = new(
        "GATEWAY_ARCHIVE_REQUIRED", "Archive this gateway instead of deleting it.", ErrorKind.Conflict);

    private PaymentGatewaySetting()
    {
    }

    public string Kind { get; private set; } = string.Empty;
    public bool Enabled { get; private set; }
    public int Priority { get; private set; }
    public string? DisplayName { get; private set; }
    public decimal? FeePercent { get; private set; }
    public bool RequiresConnectionTest { get; private set; }
    public bool IsDefault { get; private set; }

    /// <summary>Fingerprint of the credential that passed the last connection test; never the credential.</summary>
    public string? TestedCredential { get; private set; }
    public DateTimeOffset? ActivatedAt { get; private set; }
    public DateTimeOffset? ArchivedAt { get; private set; }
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

    /// <summary>Registered through the tested flow and never activated yet.</summary>
    public bool IsDraft => RequiresConnectionTest && ActivatedAt is null;

    public static Error InFlight(int count) => new(
        "IN_FLIGHT", $"{count} payments or refunds are still in flight.", ErrorKind.Conflict);

    /// <summary>A test counts only for the credential it ran with, so a changed credential needs a new test.</summary>
    public bool IsTested(string? credential)
        => !string.IsNullOrEmpty(credential) && string.Equals(credential, TestedCredential, StringComparison.Ordinal);

    public void RecordPassedTest(string credential, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(credential);
        TestedCredential = credential;
        UpdatedAt = now;
    }

    /// <summary>Always needs a passed test; from here on the gateway stays under the tested flow.</summary>
    public Result Activate(string? credential, DateTimeOffset now)
    {
        if (!IsTested(credential))
        {
            return ConnectionTestRequired;
        }

        RequiresConnectionTest = true;
        return Enable(true, now, credential);
    }

    /// <summary>Announces a committed admin action for the activity log.</summary>
    public void RecordAction(Guid actorUserId, string action, DateTimeOffset now)
        => Raise(new AdminGatewayActionRecorded(Ids.New(), now, actorUserId, action, Id));

    public void SetDefault(bool isDefault) => IsDefault = isDefault && Enabled;

    public void Archive(DateTimeOffset now)
    {
        Disable(now);
        ArchivedAt = now;
    }

    /// <summary>Registering an archived kind again starts over as an untested draft on the same row.</summary>
    public void RestoreDraft(string name, decimal feePercent, DateTimeOffset now)
    {
        Disable(now);
        ArchivedAt = null;
        ActivatedAt = null;
        TestedCredential = null;
        RequiresConnectionTest = true;
        Priority = MaxPriority;
        EditPresentation(name, feePercent, now);
    }

    public Result Enable(bool isConfigured, DateTimeOffset now, string? credential = null)
    {
        if (RequiresConnectionTest && !IsTested(credential))
        {
            return ConnectionTestRequired;
        }

        if (!isConfigured)
        {
            return PaymentErrors.GatewayNotConfigured;
        }

        Enabled = true;
        ActivatedAt ??= now;
        UpdatedAt = now;
        return Result.Success();
    }

    public void Disable(DateTimeOffset now)
    {
        Enabled = false;
        IsDefault = false;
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
