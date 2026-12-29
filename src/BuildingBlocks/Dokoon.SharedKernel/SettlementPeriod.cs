using System.Globalization;

namespace Dokoon.SharedKernel;

/// <summary>
/// One settlement period of restaurants, couriers and fleets. Periods close on days 10, 20 and 30 of the Persian
/// month (owner decision D-265); the last day of a 29-day month stands in for day 30, and day 31 opens the next period.
/// </summary>
public sealed record SettlementPeriod
{
    private static readonly PersianCalendar Calendar = new();

    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    private SettlementPeriod(DateOnly start, DateOnly end) => (Start, End) = (start, end);

    public DateOnly Start { get; }

    /// <summary>The last day, included in the period.</summary>
    public DateOnly End { get; }

    public DateTimeOffset From => Midnight(Start);

    /// <summary>The first moment after the period.</summary>
    public DateTimeOffset Until => Midnight(End.AddDays(1));

    public bool IsClosedAt(DateTimeOffset now) => now >= Until;

    public static SettlementPeriod Containing(DateOnly date)
    {
        var day = Calendar.GetDayOfMonth(date.ToDateTime(TimeOnly.MinValue));
        if (day == 31)
        {
            return new SettlementPeriod(date, date.AddDays(10));
        }

        var first = date.AddDays(1 - day);
        if (day <= 10)
        {
            var previous = first.AddDays(-1);
            var opensOnDay31 = Calendar.GetDayOfMonth(previous.ToDateTime(TimeOnly.MinValue)) == 31;
            return new SettlementPeriod(opensOnDay31 ? previous : first, first.AddDays(9));
        }

        if (day <= 20)
        {
            return new SettlementPeriod(first.AddDays(10), first.AddDays(19));
        }

        var start = first.ToDateTime(TimeOnly.MinValue);
        var length = Calendar.GetDaysInMonth(Calendar.GetYear(start), Calendar.GetMonth(start));
        return new SettlementPeriod(first.AddDays(20), first.AddDays(Math.Min(30, length) - 1));
    }

    /// <summary>The period that is open at this moment in Tehran.</summary>
    public static SettlementPeriod At(DateTimeOffset now)
        => Containing(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Tehran).DateTime));

    /// <summary>The period whose first day is <paramref name="start"/>, or null when no period starts then.</summary>
    public static SettlementPeriod? StartingOn(DateOnly start)
        => start.Year is >= 2000 and < 9000 && Containing(start) is var period && period.Start == start ? period : null;

    private static DateTimeOffset Midnight(DateOnly date)
    {
        var midnight = date.ToDateTime(TimeOnly.MinValue);
        // Iran once moved its clocks at midnight, so that hour can be missing.
        return TimeZoneInfo.ConvertTimeToUtc(Tehran.IsInvalidTime(midnight) ? midnight.AddHours(1) : midnight, Tehran);
    }
}
