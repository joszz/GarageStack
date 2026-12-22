using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

/// <summary>When the car usually leaves, learned from the first departure of each day.</summary>
public class DeparturePatternTests
{
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    // A Tuesday in winter (UTC+1), so 07:40 in Amsterdam is 06:40 UTC.
    private static readonly DateTime Now = new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

    // Local Amsterdam times to UTC.
    private static DateTime At(int daysAgo, int hour, int minute) =>
        ZoneTime.WallClockToUtc(new DateTime(2026, 12, 22).AddDays(-daysAgo).AddHours(hour).AddMinutes(minute), Amsterdam);

    // Every weekday for the last eight weeks, at minutes past seven by the day.
    private static IEnumerable<DateTime> Weekdays(Func<int, int> minuteOnDaysAgo, int weeks = 8)
    {
        for (var daysAgo = 1; daysAgo <= weeks * 7; daysAgo++)
        {
            var date = new DateTime(2026, 12, 22).AddDays(-daysAgo);
            if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            yield return At(daysAgo, 7, minuteOnDaysAgo(daysAgo));
        }
    }

    [Fact]
    public void AWeekdayRoutine_GivesAnEarlyUsualTime_OnThoseDaysOnly()
    {
        var usual = DeparturePattern.Learn(Weekdays(d => 30 + d % 20), Amsterdam, Now);

        Assert.Equal(5, usual.Times.Count);
        Assert.Null(usual.On(DayOfWeek.Saturday));
        Assert.InRange(usual.On(DayOfWeek.Monday)!.Value, new TimeOnly(7, 30), new TimeOnly(7, 40));
    }

    [Fact]
    public void OnlyTheFirstDepartureOfADayCounts()
    {
        var departures = Weekdays(_ => 40).Concat(Weekdays(_ => 40).Select(d => d.AddHours(9)));

        Assert.Equal(new TimeOnly(7, 40), DeparturePattern.Learn(departures, Amsterdam, Now).On(DayOfWeek.Wednesday));
    }

    [Fact]
    public void TimesTooFarApart_AreNoRoutine()
    {
        // Each weekday alternates between 07:00 and 10:00 from one week to the next.
        var usual = DeparturePattern.Learn(
            Weekdays(_ => 0).Select((d, i) => i % 2 == 0 ? d : d.AddHours(3)), Amsterdam, Now);

        Assert.Empty(usual.Times);
    }

    [Fact]
    public void LeavingOnFewerThanHalfOfTheDays_IsNoRoutine()
    {
        // Three Mondays out of eight.
        var mondays = Weekdays(_ => 40).Where(d => d.DayOfWeek == DayOfWeek.Monday).Take(3)
            .Append(At(55, 9, 0)); // a departure eight weeks back, so the count starts there

        Assert.Null(DeparturePattern.Learn(mondays, Amsterdam, Now).On(DayOfWeek.Monday));
    }

    [Fact]
    public void ANewInstall_LearnsFromTheWeeksItHas()
    {
        // Three weeks of history only: three Mondays out of three.
        var usual = DeparturePattern.Learn(Weekdays(_ => 40, weeks: 3), Amsterdam, Now);

        Assert.Equal(new TimeOnly(7, 40), usual.On(DayOfWeek.Monday));
    }

    [Fact]
    public void TodaysDepartures_DoNotCount_NorDoOldOnes()
    {
        // Today, and three Tuesdays from before the eight weeks.
        var departures = new[] { At(0, 7, 0), At(7 * 9, 7, 0), At(7 * 10, 7, 0), At(7 * 11, 7, 0) };

        Assert.Empty(DeparturePattern.Learn(departures, Amsterdam, Now).Times);
    }

    [Fact]
    public void BeforeTheUsualDeparture_RunsTheLeadEarlier_OnDaysWithARoutine()
    {
        var usual = new UsualDepartures(new Dictionary<DayOfWeek, TimeOnly> { [DayOfWeek.Thursday] = new(7, 40) });

        var next = ClimateScheduleCalendar.NextRunBeforeDepartureUtc(
            usual, 15, ClimateScheduleDays.Monday | ClimateScheduleDays.Thursday, Amsterdam, Now);

        // Thursday 24 December, 07:25 in Amsterdam.
        Assert.Equal(new DateTime(2026, 12, 24, 6, 25, 0, DateTimeKind.Utc), next);
    }

    [Fact]
    public void BeforeTheUsualDeparture_WithoutARoutine_HasNoRun()
    {
        Assert.Null(ClimateScheduleCalendar.NextRunBeforeDepartureUtc(
            UsualDepartures.None, 15, ClimateScheduleDays.Monday, Amsterdam, Now));
    }
}
