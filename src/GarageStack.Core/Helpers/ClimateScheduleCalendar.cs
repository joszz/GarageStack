using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// When a climate schedule runs next. A schedule is a time on the clock in its own time zone, so
/// the UTC instant moves with daylight saving time while 07:30 stays 07:30.
/// </summary>
public static class ClimateScheduleCalendar
{
    /// <summary>
    /// The first run strictly after <paramref name="afterUtc"/>: on one of <paramref name="days"/>,
    /// or on any day when none is given (a schedule that runs once). Strictly after, so a run that
    /// was just claimed is never handed out again.
    /// </summary>
    public static DateTime NextRunUtc(TimeOnly start, ClimateScheduleDays days, TimeZoneInfo zone, DateTime afterUtc)
    {
        var today = ZoneTime.DateOf(afterUtc, zone);
        // Today when the time is still ahead, else within the next seven days; the eighth day
        // covers a schedule for today's weekday whose time has already passed.
        for (var i = 0; i <= 7; i++)
        {
            var date = today.AddDays(i);
            if (days != ClimateScheduleDays.None && !days.HasFlag(date.DayOfWeek.Flag())) continue;

            var utc = ZoneTime.WallClockToUtc(date.ToDateTime(start), zone);
            if (utc > afterUtc) return utc;
        }

        throw new InvalidOperationException("A weekly schedule always runs within eight days.");
    }

    /// <summary>
    /// The first run strictly after <paramref name="afterUtc"/> of a schedule that starts
    /// <paramref name="leadMinutes"/> before the usual departure: on one of <paramref name="days"/>
    /// (any day when none is given) that has a usual departure. Null when none of the next eight
    /// days has one; the schedule then waits for a routine to show.
    /// </summary>
    public static DateTime? NextRunBeforeDepartureUtc(
        UsualDepartures usual, int leadMinutes, ClimateScheduleDays days, TimeZoneInfo zone, DateTime afterUtc)
    {
        var today = ZoneTime.DateOf(afterUtc, zone);
        for (var i = 0; i <= 7; i++)
        {
            var date = today.AddDays(i);
            if (days != ClimateScheduleDays.None && !days.HasFlag(date.DayOfWeek.Flag())) continue;
            if (usual.On(date.DayOfWeek) is not { } departure) continue;

            var utc = ZoneTime.WallClockToUtc(date.ToDateTime(departure), zone).AddMinutes(-leadMinutes);
            if (utc > afterUtc) return utc;
        }

        return null;
    }

    /// <summary>
    /// The next run of <paramref name="schedule"/> after <paramref name="afterUtc"/>: at its time, or
    /// before the usual departure from its place when it has one (<paramref name="usual"/>, none
    /// when the place has no routine or is gone). Never on the day of the run the user skipped.
    /// </summary>
    public static DateTime? NextRunUtc(ClimateSchedule schedule, TimeZoneInfo zone, DateTime afterUtc, UsualDepartures? usual)
    {
        var after = AfterSkippedDay(schedule, zone, afterUtc);
        return schedule.DepartureLeadMinutes is { } lead
            ? NextRunBeforeDepartureUtc(usual ?? UsualDepartures.None, lead, schedule.Days, zone, after)
            : NextRunUtc(schedule.StartTime, schedule.Days, zone, after);
    }

    /// <summary>
    /// Sets the next run of <paramref name="schedule"/> as the user leaves it, none while it is
    /// switched off. A run that is about to start counts as announced: whoever just set it knows.
    /// </summary>
    public static void PlanNextRun(ClimateSchedule schedule, TimeZoneInfo zone, DateTime nowUtc, UsualDepartures? usual)
    {
        schedule.NextRunUtc = schedule.Enabled ? NextRunUtc(schedule, zone, nowUtc, usual) : null;
        if (schedule.NextRunUtc <= nowUtc + ClimateScheduleLimits.AnnounceAhead)
            schedule.AnnouncedRunUtc = schedule.NextRunUtc;
    }

    // The whole day rather than the one instant: a schedule before the usual departure moves with
    // the routine, and a few minutes later that morning would be the same run again.
    private static DateTime AfterSkippedDay(ClimateSchedule schedule, TimeZoneInfo zone, DateTime afterUtc)
    {
        if (schedule.SkippedRunUtc is not { } skipped) return afterUtc;

        // A tick before midnight, since a run comes strictly after it: one at 00:00 is the next day's.
        var dayEnd = ZoneTime.StartOfDay(ZoneTime.DateOf(skipped, zone).AddDays(1), zone).AddTicks(-1);
        return dayEnd > afterUtc ? dayEnd : afterUtc;
    }
}
