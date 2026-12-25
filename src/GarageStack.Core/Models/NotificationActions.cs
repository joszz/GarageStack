namespace GarageStack.Core.Models;

/// <summary>
/// The buttons a push notification carries, by its category: what can be done about it straight
/// from the notification, without opening the app. The service worker (frontend/src/sw.ts) knows
/// each action by the same name and carries it out through the API; a browser without
/// notification buttons (Safari on iOS) shows the notification as before.
/// </summary>
public static class NotificationActions
{
    /// <summary>Locks the car, on "car left unlocked".</summary>
    public const string Lock = "lock";

    /// <summary>
    /// Logs the maintenance item as serviced today, at the odometer the car reports when the button
    /// is pressed, on a due-soon or overdue reminder.
    /// </summary>
    public const string MaintenanceDone = "maintenance-done";

    /// <summary>Keeps climate on ten minutes more, on "climate stops soon".</summary>
    public const string ClimateExtend = "climate-extend";

    /// <summary>
    /// Leaves out the run the notification names, on "climate starts soon"
    /// (POST /api/vehicles/{vin}/climate-schedules/{id}/skip).
    /// </summary>
    public const string ClimateSkip = "climate-skip";

    /// <summary>Switches climate off again, on "climate is on" from a schedule.</summary>
    public const string ClimateOff = "climate-off";

    /// <summary>
    /// Books a one-off front defrost a while before the car usually leaves, on "frost before you
    /// leave" (POST /api/vehicles/{vin}/climate-schedules/defrost-before-departure).
    /// </summary>
    public const string FrostDefrost = "frost-defrost";

    /// <summary>
    /// Tells GarageStack the set the tyre season reminder asked for is on the car now, logging the
    /// swap under the car's chosen maintenance item (POST /api/vehicles/{vin}/tyre-set/fitted).
    /// </summary>
    public const string TyresFitted = "tyres-fitted";

    /// <summary>The actions a notification of <paramref name="category"/> offers, none for most.</summary>
    public static IReadOnlyList<string> For(string? category) =>
        category == NotificationCategories.UnlockedParked ? [Lock]
        : category == NotificationCategories.ClimateRunEnding ? [ClimateExtend]
        : category == NotificationCategories.ClimateScheduleStarted ? [ClimateOff]
        : NotificationCategories.GroupOf(category) == NotificationCategories.ClimateScheduleSoon ? [ClimateSkip]
        : category == NotificationCategories.FrostWarning ? [FrostDefrost]
        : NotificationCategories.GroupOf(category) == NotificationCategories.TyreSeason ? [TyresFitted]
        : NotificationCategories.MaintenanceItemId(category) is not null ? [MaintenanceDone]
        : [];
}
