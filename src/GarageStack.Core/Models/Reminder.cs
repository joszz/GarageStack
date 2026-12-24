namespace GarageStack.Core.Models;

/// <summary>
/// Something to do for a car on a date, in the driver's own words: renewing the insurance, putting
/// the winter tyres on. Unlike a <see cref="MaintenanceItem"/> it knows no distance and no history.
/// </summary>
public class Reminder
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string? Notes { get; set; }

    /// <summary>The day it is for: a day on the calendar, in no time zone.</summary>
    public DateOnly DueOn { get; set; }

    /// <summary>Comes back this many months after it was due, once done. Null for one that does not.</summary>
    public int? RepeatMonths { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Limits shared between the model configuration and the endpoint's validation.</summary>
public static class ReminderLimits
{
    public const int NameMaxLength = 200;
    public const int NotesMaxLength = 1000;
    public const int RepeatMonthsMax = 120;

    /// <summary>The years a date is taken from; outside them it is a slip of the keyboard.</summary>
    public static readonly DateOnly Earliest = new(2000, 1, 1);
    public static readonly DateOnly Latest = new(2100, 12, 31);
}
