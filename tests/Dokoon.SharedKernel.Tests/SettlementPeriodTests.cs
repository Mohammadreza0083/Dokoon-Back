using System.Globalization;

namespace Dokoon.SharedKernel.Tests;

/// <summary>
/// Settlements close on days 10, 20 and 30 of the Persian month (owner decision D-265). In a 29-day month the last
/// day stands in for day 30, and day 31 belongs to the next period.
/// </summary>
public sealed class SettlementPeriodTests
{
    private static readonly PersianCalendar Calendar = new();

    [Theory]
    [InlineData(1405, 9, 1, 1405, 9, 1, 1405, 9, 10)] // Azar has 30 days, and so has Aban before it.
    [InlineData(1405, 9, 10, 1405, 9, 1, 1405, 9, 10)]
    [InlineData(1405, 9, 11, 1405, 9, 11, 1405, 9, 20)]
    [InlineData(1405, 9, 21, 1405, 9, 21, 1405, 9, 30)]
    [InlineData(1405, 2, 30, 1405, 2, 21, 1405, 2, 30)] // Ordibehesht has 31 days.
    [InlineData(1405, 2, 31, 1405, 2, 31, 1405, 3, 10)]
    [InlineData(1405, 3, 5, 1405, 2, 31, 1405, 3, 10)]
    [InlineData(1405, 6, 31, 1405, 6, 31, 1405, 7, 10)] // The last 31-day month of the year.
    [InlineData(1405, 12, 29, 1405, 12, 21, 1405, 12, 29)] // A 29-day Esfand.
    [InlineData(1403, 12, 30, 1403, 12, 21, 1403, 12, 30)] // A leap year.
    [InlineData(1406, 1, 1, 1406, 1, 1, 1406, 1, 10)]
    public void A_day_belongs_to_the_period_that_closes_on_10_20_or_30(int year, int month, int day,
        int startYear, int startMonth, int startDay, int endYear, int endMonth, int endDay)
    {
        var period = SettlementPeriod.Containing(Persian(year, month, day));

        period.Start.ShouldBe(Persian(startYear, startMonth, startDay));
        period.End.ShouldBe(Persian(endYear, endMonth, endDay));
    }

    [Fact]
    public void Ten_years_of_periods_touch_without_a_gap_or_an_overlap()
    {
        var period = SettlementPeriod.Containing(Persian(1400, 1, 1));
        while (period.Start < Persian(1410, 1, 1))
        {
            var next = SettlementPeriod.Containing(period.End.AddDays(1));
            next.Start.ShouldBe(period.End.AddDays(1));
            SettlementPeriod.Containing(period.End).ShouldBe(period);
            (period.End.DayNumber - period.Start.DayNumber + 1).ShouldBeInRange(9, 11);
            period = next;
        }
    }

    [Fact]
    public void A_period_runs_from_midnight_to_midnight_in_Tehran()
    {
        var period = SettlementPeriod.Containing(new DateOnly(2026, 12, 12));

        period.From.ShouldBe(new DateTimeOffset(2026, 12, 11, 20, 30, 0, TimeSpan.Zero));
        period.Until.ShouldBe(new DateTimeOffset(2026, 12, 21, 20, 30, 0, TimeSpan.Zero));
        period.IsClosedAt(period.Until.AddTicks(-1)).ShouldBeFalse();
        period.IsClosedAt(period.Until).ShouldBeTrue();
        SettlementPeriod.At(period.Until.AddTicks(-1)).ShouldBe(period);
        SettlementPeriod.At(period.Until).Start.ShouldBe(period.End.AddDays(1));
    }

    [Fact]
    public void Only_the_first_day_names_a_period()
    {
        SettlementPeriod.StartingOn(new DateOnly(2026, 12, 12))!.End.ShouldBe(new DateOnly(2026, 12, 21));
        SettlementPeriod.StartingOn(new DateOnly(2026, 12, 13)).ShouldBeNull();
        SettlementPeriod.StartingOn(DateOnly.MinValue).ShouldBeNull();
        SettlementPeriod.StartingOn(DateOnly.MaxValue).ShouldBeNull();
    }

    private static DateOnly Persian(int year, int month, int day)
        => DateOnly.FromDateTime(Calendar.ToDateTime(year, month, day, 0, 0, 0, 0));
}
