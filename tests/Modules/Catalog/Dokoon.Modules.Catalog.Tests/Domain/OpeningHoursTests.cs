using Dokoon.Modules.Catalog.Domain.Restaurants;

namespace Dokoon.Modules.Catalog.Tests.Domain;

/// <summary>
/// E4 T3 (B-22): weekly hours in Tehran time (UTC+03:30, no DST). Day 0 = Saturday. 2026-12-05 is a Saturday.
/// </summary>
public sealed class OpeningHoursTests
{
    private static readonly TimeZoneInfo Zone = CatalogTime.Tehran;

    /// <summary>A Tehran wall-clock moment in the week of Saturday 2026-12-05, as UTC.</summary>
    private static DateTimeOffset Local(int day, string time)
        => new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.FromHours(3.5)).AddDays(day).Add(TimeSpan.Parse(time, System.Globalization.CultureInfo.InvariantCulture)).ToUniversalTime();

    private static DayHours Open(int day, string from, string to) => new(day, true, TimeOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture), TimeOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture));

    private static DayHours Closed(int day) => new(day, false, null, null);

    private static WeeklySchedule Week(Func<int, DayHours> day) => WeeklySchedule.Create(Enumerable.Range(0, 7).Select(day).ToArray()).Value;

    [Fact]
    public void Tehran_is_three_and_a_half_hours_ahead_of_utc_all_year()
    {
        Zone.GetUtcOffset(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero)).ShouldBe(TimeSpan.FromHours(3.5));
        Zone.GetUtcOffset(new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero)).ShouldBe(TimeSpan.FromHours(3.5));
    }

    [Theory]
    [InlineData(DayOfWeek.Saturday, 0)]
    [InlineData(DayOfWeek.Sunday, 1)]
    [InlineData(DayOfWeek.Thursday, 5)]
    [InlineData(DayOfWeek.Friday, 6)]
    public void Day_zero_is_saturday(DayOfWeek day, int index) => WeeklySchedule.DayIndexOf(day).ShouldBe(index);

    [Theory]
    [InlineData("10:59", false)]
    [InlineData("11:00", true)]
    [InlineData("15:30", true)]
    [InlineData("22:59", true)]
    [InlineData("23:00", false)]
    public void A_same_day_range_includes_its_start_and_excludes_its_end(string time, bool open)
        => Week(d => Open(d, "11:00", "23:00")).IsOpenAt(Local(2, time), Zone).ShouldBe(open);

    [Fact]
    public void A_range_past_midnight_continues_into_the_next_morning()
    {
        // Saturday 18:00 -> Sunday 02:00; Sunday itself is closed.
        var week = Week(d => d == 0 ? Open(0, "18:00", "02:00") : Closed(d));

        week.IsOpenAt(Local(0, "23:30"), Zone).ShouldBeTrue();
        week.IsOpenAt(Local(1, "01:59"), Zone).ShouldBeTrue();
        week.IsOpenAt(Local(1, "02:00"), Zone).ShouldBeFalse();
        week.IsOpenAt(Local(0, "17:59"), Zone).ShouldBeFalse();
    }

    [Fact]
    public void Friday_night_spills_into_saturday_morning()
    {
        var week = Week(d => d == 6 ? Open(6, "20:00", "01:00") : Closed(d));

        week.IsOpenAt(Local(7, "00:30"), Zone).ShouldBeTrue(); // next Saturday 00:30
    }

    [Fact]
    public void A_closed_day_is_closed_all_day()
        => Week(d => d == 2 ? Closed(2) : Open(d, "00:00", "23:59")).IsOpenAt(Local(2, "12:00"), Zone).ShouldBeFalse();

    [Fact]
    public void The_next_opening_is_later_today_when_before_the_range()
        => Week(d => Open(d, "11:00", "23:00")).NextOpeningAfter(Local(2, "09:00"), Zone).ShouldBe(Local(2, "11:00"));

    [Fact]
    public void The_next_opening_skips_closed_days()
        => Week(d => d == 5 ? Open(5, "12:00", "16:00") : Closed(d)).NextOpeningAfter(Local(2, "09:00"), Zone).ShouldBe(Local(5, "12:00"));

    [Fact]
    public void The_next_opening_after_the_last_range_of_the_week_wraps_to_next_week()
        => Week(d => d == 0 ? Open(0, "12:00", "16:00") : Closed(d)).NextOpeningAfter(Local(0, "17:00"), Zone).ShouldBe(Local(7, "12:00"));

    [Fact]
    public void Always_closed_has_no_next_opening()
        => WeeklySchedule.AlwaysClosed.NextOpeningAfter(Local(0, "12:00"), Zone).ShouldBeNull();

    [Fact]
    public void Today_text_is_the_local_range_or_empty()
    {
        var week = Week(d => d == 3 ? Closed(3) : Open(d, "11:00", "02:30"));

        week.TodayText(Local(2, "12:00"), Zone).ShouldBe("11:00-02:30");
        week.TodayText(Local(3, "12:00"), Zone).ShouldBe(string.Empty);
    }

    [Fact]
    public void Days_come_back_ordered_by_day()
    {
        var shuffled = new[] { 3, 0, 6, 1, 5, 2, 4 }.Select(d => Open(d, "10:00", "20:00")).ToArray();

        WeeklySchedule.Create(shuffled).Value.Days.Select(d => d.Day).ShouldBe([0, 1, 2, 3, 4, 5, 6]);
    }

    public static TheoryData<DayHours[]> InvalidWeeks => new()
    {
        Enumerable.Range(0, 6).Select(d => new DayHours(d, false, null, null)).ToArray(),                     // 6 days
        Enumerable.Range(0, 8).Select(d => new DayHours(d % 7, false, null, null)).ToArray(),                 // 8 days
        Enumerable.Range(0, 7).Select(d => new DayHours(d == 6 ? 0 : d, false, null, null)).ToArray(),        // Saturday twice, no Friday
        Enumerable.Range(0, 7).Select(d => new DayHours(d == 6 ? 7 : d, false, null, null)).ToArray(),        // day 7
        Enumerable.Range(0, 7).Select(d => new DayHours(d, true, null, null)).ToArray(),            // open without times
        Enumerable.Range(0, 7).Select(d => new DayHours(d, true, new TimeOnly(10, 0), new TimeOnly(10, 0))).ToArray(), // from == to
        Enumerable.Range(0, 7).Select(d => new DayHours(d, false, new TimeOnly(10, 0), new TimeOnly(12, 0))).ToArray(), // closed with times
    };

    [Theory]
    [MemberData(nameof(InvalidWeeks))]
    public void An_invalid_week_is_hours_invalid(DayHours[] days)
        => WeeklySchedule.Create(days).Error.Code.ShouldBe("HOURS_INVALID");
}
