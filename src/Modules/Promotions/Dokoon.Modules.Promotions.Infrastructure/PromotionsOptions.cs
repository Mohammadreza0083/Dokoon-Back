using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class PromotionsOptions
{
    public int FailedLookupLimit { get; set; } = 10;
    public int FailedLookupWindowMinutes { get; set; } = 10;
    public int ReservationSweepMinutes { get; set; } = 60;
}

public sealed class PromotionsOptionsValidator : IValidateOptions<PromotionsOptions>
{
    public ValidateOptionsResult Validate(string? name, PromotionsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (options.FailedLookupLimit is < 3 or > 50)
        {
            failures.Add("Promotions:FailedLookupLimit must be between 3 and 50.");
        }

        if (options.FailedLookupWindowMinutes is < 1 or > 60)
        {
            failures.Add("Promotions:FailedLookupWindowMinutes must be between 1 and 60.");
        }

        if (options.ReservationSweepMinutes is < 15 or > 1440)
        {
            failures.Add("Promotions:ReservationSweepMinutes must be between 15 and 1440.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
