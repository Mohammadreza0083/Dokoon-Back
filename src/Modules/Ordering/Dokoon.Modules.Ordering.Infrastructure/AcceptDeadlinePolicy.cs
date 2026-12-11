// TDD skeleton (E6)
using Dokoon.Modules.Ordering.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class AcceptDeadlineOptions
{
    public int AcceptTimeoutSeconds { get; set; } = 600;
}

public sealed class AcceptDeadlineOptionsValidator : IValidateOptions<AcceptDeadlineOptions>
{
    public ValidateOptionsResult Validate(string? name, AcceptDeadlineOptions options)
        => throw new NotImplementedException();
}

public sealed class AcceptDeadlinePolicy(IOptions<AcceptDeadlineOptions> options) : IAcceptDeadlinePolicy
{
    public int AcceptTimeoutSec
    {
        get
        {
            _ = options;
            throw new NotImplementedException();
        }
    }
}
