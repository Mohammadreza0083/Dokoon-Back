using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Contracts;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class AcceptDeadlineOptions
{
    public int AcceptTimeoutSeconds { get; set; } = 600;
    public int PaymentTimeoutSeconds { get; set; } = 900;
}

public sealed class AcceptDeadlineOptionsValidator : IValidateOptions<AcceptDeadlineOptions>
{
    public const int MinSeconds = 60;
    public const int MaxSeconds = 3600;
    public const int MinPaymentSeconds = 300;
    public const int MaxPaymentSeconds = 3600;

    public ValidateOptionsResult Validate(string? name, AcceptDeadlineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (options.AcceptTimeoutSeconds is < MinSeconds or > MaxSeconds)
        {
            failures.Add($"Ordering:AcceptTimeoutSeconds must be between {MinSeconds} and {MaxSeconds}.");
        }

        if (options.PaymentTimeoutSeconds is < MinPaymentSeconds or > MaxPaymentSeconds)
        {
            failures.Add($"Ordering:PaymentTimeoutSeconds must be between {MinPaymentSeconds} and {MaxPaymentSeconds}.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>The owner-approved 10-minute accept window and 15-minute payment window.</summary>
public sealed class AcceptDeadlinePolicy(IOptions<AcceptDeadlineOptions> options) : IAcceptDeadlinePolicy, IOrderPolicyInfo
{
    public int AcceptTimeoutSec => options.Value.AcceptTimeoutSeconds;
    public int PaymentTimeoutSec => options.Value.PaymentTimeoutSeconds;
}
