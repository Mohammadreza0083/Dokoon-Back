namespace Dokoon.Modules.Dispatch.Domain.Jobs;


public static class OfferEconomics
{
    /// <summary>The search radius of a wave: Initial, growing by Step, never past Max.</summary>
    public static double RadiusForWave(int wave, DispatchOptions o)
    {
        ArgumentNullException.ThrowIfNull(o);
        var effective = Math.Max(wave, 1);
        return Math.Min(o.InitialRadiusKm + (effective - 1) * o.RadiusStepKm, o.MaxRadiusKm);
    }

    /// <summary>A rough ETA: the combined distance at 20 km/h with a road factor, floored at five minutes.</summary>
    public static int Minutes(double kmToRest, double km)
        => Math.Max(5, (int)Math.Ceiling((kmToRest + km) * 1.3 / 20 * 60));
}
