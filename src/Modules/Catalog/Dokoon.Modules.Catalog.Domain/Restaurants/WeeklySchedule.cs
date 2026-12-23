using System.Globalization;
using Dokoon.SharedKernel;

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
    private const int DaysPerWeek = 7;

    private WeeklySchedule(DayHours[] days) => Days = Array.AsReadOnly(days);

    /// <summary>Every day closed: the schedule of a new restaurant.</summary>
    public static WeeklySchedule AlwaysClosed { get; } = new(
        Enumerable.Range(0, DaysPerWeek).Select(day => new DayHours(day, false, null, null)).ToArray());

    /// <summary>Ordered by day, 0..6.</summary>
    public IReadOnlyList<DayHours> Days { get; }

    /// <returns><c>HOURS_INVALID</c> unless there are exactly 7 days, each 0..6 once, every open day with From != To, closed days without times.</returns>
    public static Result<WeeklySchedule> Create(IReadOnlyList<DayHours> days)
    {
        ArgumentNullException.ThrowIfNull(days);
        if (days.Count != DaysPerWeek || days.Select(d => d.Day).Distinct().Count() != DaysPerWeek
            || days.Any(d => d.Day is < 0 or >= DaysPerWeek || (d.Open
                ? d.From is null || d.To is null || d.From == d.To
                : d.From is not null || d.To is not null)))
        {
            return CatalogErrors.HoursInvalid;
        }

        return new WeeklySchedule(days.OrderBy(day => day.Day).ToArray());
    }

    /// <summary>0 = Saturday .. 6 = Friday.</summary>
    public static int DayIndexOf(DayOfWeek day) => ((int)day + 1) % DaysPerWeek;

    /// <summary>Inside today's range, or inside the part of yesterday's range that runs past midnight.</summary>
    public bool IsOpenAt(DateTimeOffset utc, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(utc, zone);
        var day = DayIndexOf(local.DayOfWeek);
        var time = TimeOnly.FromDateTime(local.DateTime);
        var today = Days[day];
        var yesterday = Days[(day + DaysPerWeek - 1) % DaysPerWeek];
        return (today.Open && time >= today.From && (today.To < today.From || time < today.To))
            || (yesterday.Open && yesterday.To < yesterday.From && time < yesterday.To);
    }

    /// <summary>The start (UTC) of the next range that begins after <paramref name="utc"/> within 7 days, or null.</summary>
    public DateTimeOffset? NextOpeningAfter(DateTimeOffset utc, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(utc, zone);
        for (var offset = 0; offset <= DaysPerWeek; offset++)
        {
            var date = local.Date.AddDays(offset);
            var day = Days[DayIndexOf(date.DayOfWeek)];
            if (day.Open && day.From is { } from)
            {
                var opening = TimeZoneInfo.ConvertTimeToUtc(date.Add(from.ToTimeSpan()), zone);
                if (opening > utc && opening <= utc.AddDays(DaysPerWeek))
                {
                    return opening;
                }
            }
        }

        return null;
    }

    /// <summary>Today's local range as <c>HH:mm-HH:mm</c>, or an empty string when today is closed.</summary>
    public string TodayText(DateTimeOffset utc, TimeZoneInfo zone)
    {
        var today = Days[DayIndexOf(TimeZoneInfo.ConvertTime(utc, zone).DayOfWeek)];
        return today.Open ? string.Create(CultureInfo.InvariantCulture, $"{today.From:HH\\:mm}-{today.To:HH\\:mm}") : string.Empty;
    }
}

/// <summary>The time zone every restaurant uses. Linux id Asia/Tehran; Windows id via IANA conversion.</summary>
public static class CatalogTime
{
    public static TimeZoneInfo Tehran { get; } = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    public static DateTimeOffset NextMidnight(DateTimeOffset now)
    {
        var midnight = TimeZoneInfo.ConvertTime(now, Tehran).Date.AddDays(1);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(Tehran.IsInvalidTime(midnight) ? midnight.AddHours(1) : midnight, Tehran));
    }
}
