// TDD skeleton (E4): signatures only; OpeningHoursTests define the behavior.
namespace Dokoon.Modules.Catalog.Domain.Restaurants;

/// <summary>
/// One day of the week as the restaurant contract has it: <paramref name="Day"/> 0 = Saturday .. 6 = Friday.
/// An open day needs <paramref name="From"/> and <paramref name="To"/>; <c>To &lt;= From</c> means the
/// range runs past midnight into the next day.
/// </summary>
public sealed record DayHours(int Day, bool Open, TimeOnly? From, TimeOnly? To);

/// <summary>Seven <see cref="DayHours"/>, one per day, read in restaurant local time (Asia/Tehran).</summary>
public sealed class WeeklySchedule
{
    private WeeklySchedule() { }

    /// <summary>Every day closed: the schedule of a new restaurant.</summary>
    public static WeeklySchedule AlwaysClosed => throw new NotImplementedException();

    /// <summary>Ordered by day, 0..6.</summary>
    public IReadOnlyList<DayHours> Days => throw new NotImplementedException();

    /// <returns><c>HOURS_INVALID</c> unless there are exactly 7 days, each 0..6 once, every open day with From != To, closed days without times.</returns>
    public static Dokoon.SharedKernel.Result<WeeklySchedule> Create(IReadOnlyList<DayHours> days) => throw new NotImplementedException();

    /// <summary>0 = Saturday .. 6 = Friday.</summary>
    public static int DayIndexOf(DayOfWeek day) => throw new NotImplementedException();

    /// <summary>Inside today's range, or inside the part of yesterday's range that runs past midnight.</summary>
    public bool IsOpenAt(DateTimeOffset utc, TimeZoneInfo zone) => throw new NotImplementedException();

    /// <summary>The start (UTC) of the next range that begins after <paramref name="utc"/> within 7 days, or null.</summary>
    public DateTimeOffset? NextOpeningAfter(DateTimeOffset utc, TimeZoneInfo zone) => throw new NotImplementedException();

    /// <summary>Today's local range as <c>HH:mm-HH:mm</c>, or an empty string when today is closed.</summary>
    public string TodayText(DateTimeOffset utc, TimeZoneInfo zone) => throw new NotImplementedException();
}

/// <summary>The time zone every restaurant uses. Linux id Asia/Tehran; Windows id via IANA conversion.</summary>
public static class CatalogTime
{
    public static TimeZoneInfo Tehran => throw new NotImplementedException();
}
