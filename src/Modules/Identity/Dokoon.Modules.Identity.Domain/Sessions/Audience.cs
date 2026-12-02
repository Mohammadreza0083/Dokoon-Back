namespace Dokoon.Modules.Identity.Domain.Sessions;

public enum Audience { Customer, Restaurant, Courier, FleetManager, Admin }

public static class AudienceNames
{
    /// <summary>The value of the "audience" claim and of the audience column.</summary>
    public static string ToClaim(this Audience audience) => audience switch
    {
        Audience.Customer => "customer",
        Audience.Restaurant => "restaurant",
        Audience.Courier => "courier",
        Audience.FleetManager => "fleet-manager",
        Audience.Admin => "admin",
        _ => throw new ArgumentOutOfRangeException(nameof(audience), audience, "Unknown audience."),
    };

    /// <summary>Exact, case-sensitive match: a claim that is not spelled right is not an audience.</summary>
    public static bool TryParse(string? value, out Audience audience)
    {
        foreach (var candidate in Enum.GetValues<Audience>())
        {
            if (string.Equals(candidate.ToClaim(), value, StringComparison.Ordinal))
            {
                audience = candidate;
                return true;
            }
        }

        audience = default;
        return false;
    }
}
