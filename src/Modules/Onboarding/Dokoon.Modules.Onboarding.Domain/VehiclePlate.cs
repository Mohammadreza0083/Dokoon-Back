using System.Text.RegularExpressions;

namespace Dokoon.Modules.Onboarding.Domain;

/// <summary>
/// Iranian plates (owner decision 22). A motorcycle has 3 + 5 digits; a car has 2 digits, a letter,
/// 3 digits and the 2-digit region. Stored without separators and with ASCII digits.
/// </summary>
public static partial class VehiclePlate
{
    public static string Normalize(string plate)
    {
        ArgumentNullException.ThrowIfNull(plate);
        return string.Concat(plate.Where(c => !char.IsWhiteSpace(c) && c is not ('-' or '\u200C')).Select(c => c switch
        {
            >= '\u06F0' and <= '\u06F9' => (char)('0' + (c - '\u06F0')),
            >= '\u0660' and <= '\u0669' => (char)('0' + (c - '\u0660')),
            '\u064A' => '\u06CC',
            '\u0643' => '\u06A9',
            _ => c,
        }));
    }

    public static bool IsValid(VehicleType vehicleType, string? plate)
        => plate is not null && (vehicleType == VehicleType.Car ? Car() : Motorcycle()).IsMatch(Normalize(plate));

    public static string FormatMessage(VehicleType vehicleType) => vehicleType == VehicleType.Car
        ? "A car plate is two digits, a letter, three digits and the two-digit region."
        : "A motorcycle plate is three digits followed by five digits.";

    [GeneratedRegex(@"\A[0-9]{8}\z")]
    private static partial Regex Motorcycle();

    /// <summary>One Persian letter; the government plate spells its letter out as alef-lam-feh.</summary>
    [GeneratedRegex(@"\A[0-9]{2}(?:\u0627\u0644\u0641|[\u0621-\u063A\u0641-\u0648\u067E\u0686\u0698\u06A9\u06AF\u06CC])[0-9]{5}\z")]
    private static partial Regex Car();
}
