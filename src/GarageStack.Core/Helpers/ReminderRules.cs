namespace GarageStack.Core.Helpers;

public enum ReminderStage
{
    /// <summary>More than a week to go.</summary>
    None,

    /// <summary>Within a week, but not today yet.</summary>
    Ahead,

    /// <summary>Today, or a day that has passed without it being done.</summary>
    Due,
}

/// <summary>When a reminder is worth a notification, and when a repeating one is for next.</summary>
public static class ReminderRules
{
    /// <summary>How long ahead the first notification comes.</summary>
    public const int NoticeDays = 7;

    public static ReminderStage StageOf(DateOnly dueOn, DateOnly today) =>
        (dueOn.DayNumber - today.DayNumber) switch
        {
            <= 0 => ReminderStage.Due,
            <= NoticeDays => ReminderStage.Ahead,
            _ => ReminderStage.None,
        };

    /// <summary>
    /// The day a repeating reminder done on <paramref name="today"/> is for next. It keeps to its
    /// own rhythm, so one done late or early does not drift, and skips the days already gone by.
    /// </summary>
    public static DateOnly Next(DateOnly dueOn, int repeatMonths, DateOnly today)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(repeatMonths, 1);

        // Counted from the first day each time: 31 January, 28 February, 31 March.
        var times = 1;
        while (dueOn.AddMonths(times * repeatMonths) <= today) times++;
        return dueOn.AddMonths(times * repeatMonths);
    }
}
