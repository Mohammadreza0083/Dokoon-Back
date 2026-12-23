namespace Dokoon.Modules.Dispatch.Domain.Jobs;

public sealed record DispatchWaveRule(double? RadiusKm, int Seconds);

public sealed record DispatchWavePolicy(int LeadMinutes, IReadOnlyList<DispatchWaveRule> Waves, int RepeatSeconds)
{
    public static DispatchWavePolicy Default { get; } = new(4,
        Array.AsReadOnly<DispatchWaveRule>([new(3, 60), new(6, 60), new(null, 60)]), 60);

    public DateTimeOffset? Schedule(DateTimeOffset? estimatedReadyAt, DateTimeOffset? readyAt)
    {
        var early = estimatedReadyAt?.AddMinutes(-LeadMinutes);
        return readyAt is { } actual && (early is null || actual < early) ? actual : early;
    }
}

public sealed record ActiveCourierWave(double? RadiusKm, DateTimeOffset ExpiresAt);
