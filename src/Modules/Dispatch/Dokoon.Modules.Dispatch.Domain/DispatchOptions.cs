// TDD skeleton (E7)
namespace Dokoon.Modules.Dispatch.Domain;


public sealed class DispatchOptions
{
    public int OfferTtlSeconds { get; set; } = 180;
    public int WaveSize { get; set; } = 5;
    public double InitialRadiusKm { get; set; } = 3;
    public double RadiusStepKm { get; set; } = 2;
    public double MaxRadiusKm { get; set; } = 8;
    public int LocationFreshSeconds { get; set; } = 120;
    public int StuckAfterMinutes { get; set; } = 10;
    public int WaveTickSeconds { get; set; } = 5;
}
