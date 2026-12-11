using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Contracts;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class AcceptDeadlineOptions
{
    public int AcceptTimeoutSeconds { get; set; } = 600;
}

public sealed class AcceptDeadlineOptionsValidator : IValidateOptions<AcceptDeadlineOptions>
{
    public const int MinSeconds = 60;
    public const int MaxSeconds = 3600;

    public ValidateOptionsResult Validate(string? name, AcceptDeadlineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.AcceptTimeoutSeconds is >= MinSeconds and <= MaxSeconds
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"Ordering:AcceptTimeoutSeconds must be between {MinSeconds} and {MaxSeconds}.");
    }
}

/// <summary>The owner-approved 10-minute accept window; Catalog reads it through <see cref="IOrderPolicyInfo"/>.</summary>
public sealed class AcceptDeadlinePolicy(IOptions<AcceptDeadlineOptions> options) : IAcceptDeadlinePolicy, IOrderPolicyInfo
{
    public int AcceptTimeoutSec => options.Value.AcceptTimeoutSeconds;
}
