using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Leaving out one run of a climate schedule, for a day the car stays home, without switching the
/// schedule off and having to remember to switch it on again.
/// </summary>
public static class ClimateScheduleSkip
{
    /// <summary>
    /// Skips the run at <paramref name="runUtc"/>, which has to be the schedule's next one: a button
    /// pressed after that run started must not take the one after it. A repeating schedule moves on
    /// to its next day, a one-off switches off. True as well when that run was skipped already, on
    /// another device for example; false when it is not the next run (any more), and nothing changes.
    /// </summary>
    public static bool TrySkip(ClimateSchedule schedule, DateTime runUtc, TimeZoneInfo zone, DateTime nowUtc, UsualDepartures? usual)
    {
        if (IsRun(schedule.SkippedRunUtc, runUtc)) return true;
        if (!schedule.Enabled || !IsRun(schedule.NextRunUtc, runUtc)) return false;

        schedule.SkippedRunUtc = schedule.NextRunUtc;
        if (schedule.Days == ClimateScheduleDays.None) schedule.Enabled = false;
        ClimateScheduleCalendar.PlanNextRun(schedule, zone, nowUtc, usual);
        return true;
    }

    /// <summary>
    /// Has the schedule run after all, when the run it skipped is still ahead. Once that time has
    /// passed there is nothing left to undo, and the schedule stays as it is.
    /// </summary>
    public static void Undo(ClimateSchedule schedule, TimeZoneInfo zone, DateTime nowUtc, UsualDepartures? usual)
    {
        if (schedule.SkippedRunUtc is not { } skipped || skipped <= nowUtc) return;

        schedule.SkippedRunUtc = null;
        // Skipping a one-off is what switched it off.
        if (schedule.Days == ClimateScheduleDays.None) schedule.Enabled = true;
        ClimateScheduleCalendar.PlanNextRun(schedule, zone, nowUtc, usual);
    }

    // Runs are whole minutes, and a notification names its run to the minute.
    private static bool IsRun(DateTime? planned, DateTime runUtc) =>
        planned is { } at && at.Ticks / TimeSpan.TicksPerMinute == runUtc.Ticks / TimeSpan.TicksPerMinute;
}
