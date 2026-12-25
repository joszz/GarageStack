using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class ClimateScheduleSkipTests
{
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    // Friday 9 October 2026, 07:00 in Amsterdam, half an hour before the run.
    private static readonly DateTime Now = Utc(9, 5, 0);
    private static readonly DateTime Run = Utc(9, 5, 30);

    private static DateTime Utc(int day, int hour, int minute) => new(2026, 10, day, hour, minute, 0, DateTimeKind.Utc);

    private static ClimateSchedule At0730(ClimateScheduleDays days, DateTime? next = null) => new()
    {
        Enabled = true,
        StartTime = new TimeOnly(7, 30),
        Days = days,
        TimeZoneId = "Europe/Amsterdam",
        NextRunUtc = next ?? Run,
    };

    private const ClimateScheduleDays Weekdays = ClimateScheduleDays.Monday | ClimateScheduleDays.Tuesday
        | ClimateScheduleDays.Wednesday | ClimateScheduleDays.Thursday | ClimateScheduleDays.Friday;

    [Fact]
    public void ARepeatingSchedule_StaysOn_AndGoesOnWithItsNextDay()
    {
        var schedule = At0730(Weekdays);

        Assert.True(ClimateScheduleSkip.TrySkip(schedule, Run, Amsterdam, Now, null));

        Assert.True(schedule.Enabled);
        Assert.Equal(Run, schedule.SkippedRunUtc);
        Assert.Equal(Utc(12, 5, 30), schedule.NextRunUtc);
    }

    // The next run can be days away, so the one after it is further than a week.
    [Fact]
    public void AWeeklyRunDaysAhead_MovesOnAWeekFromThatRun()
    {
        var schedule = At0730(ClimateScheduleDays.Monday, Utc(12, 5, 30));

        Assert.True(ClimateScheduleSkip.TrySkip(schedule, Utc(12, 5, 30), Amsterdam, Now, null));

        Assert.Equal(Utc(19, 5, 30), schedule.NextRunUtc);
    }

    [Fact]
    public void AMidnightRun_OfTheDayAfter_IsNotSkippedWithIt()
    {
        var schedule = At0730(ClimateScheduleDays.Friday | ClimateScheduleDays.Saturday, Utc(8, 22, 0));
        schedule.StartTime = TimeOnly.MinValue;

        Assert.True(ClimateScheduleSkip.TrySkip(schedule, Utc(8, 22, 0), Amsterdam, Utc(8, 21, 50), null));

        Assert.Equal(Utc(9, 22, 0), schedule.NextRunUtc);
    }

    // A button pressed once the run has started must not take tomorrow's.
    [Fact]
    public void ARunThatIsNotTheNextOne_IsRefused_AndChangesNothing()
    {
        var schedule = At0730(Weekdays, Utc(12, 5, 30));

        Assert.False(ClimateScheduleSkip.TrySkip(schedule, Run, Amsterdam, Now, null));

        Assert.Null(schedule.SkippedRunUtc);
        Assert.Equal(Utc(12, 5, 30), schedule.NextRunUtc);
    }

    [Fact]
    public void TheSameRunSkippedTwice_IsSkippedOnce()
    {
        var schedule = At0730(Weekdays);
        ClimateScheduleSkip.TrySkip(schedule, Run, Amsterdam, Now, null);

        Assert.True(ClimateScheduleSkip.TrySkip(schedule, Run, Amsterdam, Now, null));

        Assert.Equal(Utc(12, 5, 30), schedule.NextRunUtc);
    }

    [Fact]
    public void AOneOff_SwitchesOff_AndOnAgainWhenUndone()
    {
        var schedule = At0730(ClimateScheduleDays.None);

        Assert.True(ClimateScheduleSkip.TrySkip(schedule, Run, Amsterdam, Now, null));
        Assert.False(schedule.Enabled);
        Assert.Null(schedule.NextRunUtc);

        ClimateScheduleSkip.Undo(schedule, Amsterdam, Now, null);
        Assert.True(schedule.Enabled);
        Assert.Null(schedule.SkippedRunUtc);
        Assert.Equal(Run, schedule.NextRunUtc);
    }

    [Fact]
    public void Undone_ItRunsAfterAll()
    {
        var schedule = At0730(Weekdays);
        ClimateScheduleSkip.TrySkip(schedule, Run, Amsterdam, Now, null);

        ClimateScheduleSkip.Undo(schedule, Amsterdam, Now, null);

        Assert.Null(schedule.SkippedRunUtc);
        Assert.Equal(Run, schedule.NextRunUtc);
    }

    // Undone too late, a one-off would otherwise run tomorrow.
    [Fact]
    public void UndoneOnceItsTimeHasPassed_NothingChanges()
    {
        var schedule = At0730(ClimateScheduleDays.None);
        ClimateScheduleSkip.TrySkip(schedule, Run, Amsterdam, Now, null);

        ClimateScheduleSkip.Undo(schedule, Amsterdam, Run.AddMinutes(1), null);

        Assert.False(schedule.Enabled);
        Assert.Null(schedule.NextRunUtc);
    }

    // The Worker works these out again every hour; the routine a little later is the same morning.
    [Fact]
    public void ADepartureThatMovesLater_StaysSkippedThatDay()
    {
        var schedule = At0730(Weekdays);
        schedule.DepartureLeadMinutes = 15;
        ClimateScheduleSkip.TrySkip(schedule, Run, Amsterdam, Now, Leaving(7, 45));

        Assert.Equal(Utc(12, 5, 45), ClimateScheduleCalendar.NextRunUtc(schedule, Amsterdam, Now, Leaving(8, 0)));
    }

    private static UsualDepartures Leaving(int hour, int minute) => new(
        Enum.GetValues<DayOfWeek>().ToDictionary(day => day, _ => new TimeOnly(hour, minute)));

    [Theory]
    [InlineData(20, false)]
    [InlineData(15, true)]
    [InlineData(5, true)]
    public void ARunSetShortlyBeforeItStarts_CountsAsAnnounced(int minutesAhead, bool announced)
    {
        var schedule = At0730(Weekdays);

        ClimateScheduleCalendar.PlanNextRun(schedule, Amsterdam, Run.AddMinutes(-minutesAhead), null);

        Assert.Equal(announced ? Run : null, schedule.AnnouncedRunUtc);
    }
}
