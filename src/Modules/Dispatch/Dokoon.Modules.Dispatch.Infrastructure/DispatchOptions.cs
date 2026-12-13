using Dokoon.Modules.Dispatch.Domain;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Dispatch.Infrastructure;

/// <summary>
/// Fail-closed bounds for the dispatch tunables (the Global Constraints table of the E7 plan):
/// a bad or missing value stops start-up instead of silently changing wave behaviour.
/// </summary>
public sealed class DispatchOptionsValidator : IValidateOptions<DispatchOptions>
{
    public ValidateOptionsResult Validate(string? name, DispatchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        Range(failures, nameof(options.OfferTtlSeconds), options.OfferTtlSeconds, 30, 600);
        Range(failures, nameof(options.WaveSize), options.WaveSize, 1, 20);
        Range(failures, nameof(options.InitialRadiusKm), options.InitialRadiusKm, 0.5, 20);
        Range(failures, nameof(options.RadiusStepKm), options.RadiusStepKm, 0, 10);
        Range(failures, nameof(options.MaxRadiusKm), options.MaxRadiusKm, options.InitialRadiusKm, 30);
        Range(failures, nameof(options.LocationFreshSeconds), options.LocationFreshSeconds, 30, 900);
        Range(failures, nameof(options.StuckAfterMinutes), options.StuckAfterMinutes, 1, 120);
        Range(failures, nameof(options.WaveTickSeconds), options.WaveTickSeconds, 1, 60);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void Range(List<string> failures, string key, int value, int min, int max)
    {
        if (value < min || value > max)
        {
            failures.Add($"Dispatch:{key} must be between {min} and {max}.");
        }
    }

    private static void Range(List<string> failures, string key, double value, double min, double max)
    {
        if (!double.IsFinite(value) || value < min || value > max)
        {
            failures.Add($"Dispatch:{key} must be between {min} and {max}.");
        }
    }
}
