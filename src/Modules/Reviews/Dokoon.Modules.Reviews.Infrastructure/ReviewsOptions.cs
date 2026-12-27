using Dokoon.Modules.Reviews.Application.Abstractions;
using Dokoon.Modules.Reviews.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Reviews.Infrastructure;

public sealed class ReviewsOptions
{
    public bool AutoApprove { get; set; } = true;
    public int EligibilityDays { get; set; } = 30;
}

public sealed class ReviewSettings(IOptions<ReviewsOptions> options, ReviewsDbContext db) : IReviewSettings
{
    public async Task<bool> AutoApproveAsync(CancellationToken ct)
        => await db.Settings.Select(x => (bool?)x.AutoApprove).SingleOrDefaultAsync(ct) ?? options.Value.AutoApprove;
}

public sealed class ReviewsOptionsValidator : IValidateOptions<ReviewsOptions>
{
    public ValidateOptionsResult Validate(string? name, ReviewsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (options.EligibilityDays is < 1 or > 365)
        {
            failures.Add("Reviews:EligibilityDays must be between 1 and 365.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
