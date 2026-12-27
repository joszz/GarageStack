using System.Globalization;

namespace GarageStack.Core.Models;

/// <summary>
/// The <see cref="AppNotification.Category"/> values the Worker emits. The frontend keys its
/// notification-type filter and icons on the same strings (frontend/src/utils/notificationCategories.ts),
/// so a rename here is a rename there too.
/// </summary>
public static class NotificationCategories
{
    public const string LowTyre = "low-tyre";
    public const string HighTyre = "high-tyre";
    // One tyre losing air the other three keep, over days: a slow puncture.
    public const string SlowPuncture = "slow-puncture";
    public const string LowEv = "low-ev";
    public const string ChargingComplete = "charging-complete";
    // Charging stopped for a fault the car named.
    public const string ChargingInterrupted = "charging-interrupted";
    // A car that can charge was left at a saved place below that place's level, not plugged in.
    public const string NotPluggedIn = "not-plugged-in";
    // The evening before the car usually leaves a place, its charge is short of what that day's drives usually use.
    public const string ChargeForDeparture = "charge-for-departure";
    public const string EngineStart = "engine-start";
    public const string UnlockedParked = "unlocked-parked";
    // The car was left unlocked and GarageStack locked it (AutoLockRule).
    public const string AutoLocked = "auto-locked";
    public const string DoorsOpenParked = "doors-open-parked";
    public const string WindowsOpenParked = "windows-open-parked";
    // Rain is forecast where the car is parked with a window open (WEATHER_ENABLED).
    public const string RainWindowsOpen = "rain-windows-open";
    // Frost is forecast before the car usually leaves the place it is parked at (WEATHER_ENABLED).
    public const string FrostWarning = "frost-warning";
    // Phone fusion found a trip driven with none of the drivers' phones on board, and each of them elsewhere.
    public const string UnknownDriver = "unknown-driver";
    // The car reported a position away from where it parked, with the engine off.
    public const string MovedParked = "moved-parked";
    // A message from the official MG app, passed on as SAIC wrote it.
    public const string VehicleMessage = "vehicle-message";
    // A climate schedule could not start climate, or did not hear whether it had.
    public const string ClimateSchedule = "climate-schedule";
    // A climate schedule started climate; the notification offers to switch it off again.
    public const string ClimateScheduleStarted = ClimateSchedule + "-started";
    // What the heads-up before a climate schedule's run is switched off as.
    public const string ClimateScheduleSoon = ClimateSchedule + "-soon";
    // What the user switches climate run notifications off as: the categories below.
    public const string ClimateRun = "climate-run";
    // Climate was to be kept on longer, but the car would not start it again.
    public const string ClimateRunFailed = ClimateRun + "-failed";
    // Climate stops for good in a couple of minutes; the notification offers to extend it.
    public const string ClimateRunEnding = ClimateRun + "-ending";
    public const string Low12V = "low-12v";
    public const string LowFuel = "low-fuel";
    // The gateway could not sign in to the MG account, so no data arrives until it can.
    public const string GatewayLogin = "gateway-login";
    // The car has not reported for longer than it should.
    public const string DataStale = "data-stale";
    // The car parked at, or drove away from, a saved place that asks for it (CommutePlace.Notify).
    public const string PlaceArrival = "place-arrival";
    public const string PlaceDeparture = "place-departure";
    // A run of a favourite route that asks for it was saved (FavouriteRoute.Notify), with its time.
    public const string FavouriteRoute = "favourite-route";
    // What the car did last week or last month: trips, distance and what it used.
    public const string WeeklySummary = "weekly-summary";
    public const string MonthlySummary = "monthly-summary";

    /// <summary>
    /// The notice that a climate schedule is about to run. The run is part of it, for its button to
    /// skip that run and no other.
    /// </summary>
    public static string ClimateScheduleSoonFor(int scheduleId, DateTime runUtc) =>
        string.Create(CultureInfo.InvariantCulture, $"{ClimateScheduleSoon}-{scheduleId}-{runUtc:yyyyMMdd'T'HHmm}");

    // What the maintenance categories below are grouped as wherever the user picks types.
    public const string Maintenance = "maintenance";

    private const string MaintenanceOverduePrefix = Maintenance + "-overdue-";
    private const string MaintenanceDueSoonPrefix = Maintenance + "-due-soon-";

    /// <summary>Maintenance categories carry the item id so one item's alert cannot suppress another's.</summary>
    public static string MaintenanceOverdue(int itemId) =>
        string.Create(CultureInfo.InvariantCulture, $"{MaintenanceOverduePrefix}{itemId}");

    public static string MaintenanceDueSoon(int itemId) =>
        string.Create(CultureInfo.InvariantCulture, $"{MaintenanceDueSoonPrefix}{itemId}");

    /// <summary>The item a due-soon or overdue maintenance category names, or null for any other category.</summary>
    public static int? MaintenanceItemId(string? category)
    {
        if (category is null) return null;
        foreach (var prefix in (ReadOnlySpan<string>)[MaintenanceOverduePrefix, MaintenanceDueSoonPrefix])
        {
            if (category.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(category.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return id;
        }
        return null;
    }

    // What the driver's own reminders below are grouped as.
    public const string Reminder = "reminder";

    /// <summary>
    /// The notice a week before a reminder. The day is part of it, so a reminder put on another day,
    /// or come back a year later, is not held back by the notice for the day it had.
    /// </summary>
    public static string ReminderAhead(int reminderId, DateOnly dueOn) =>
        string.Create(CultureInfo.InvariantCulture, $"{Reminder}-ahead-{reminderId}-{dueOn:yyyyMMdd}");

    /// <summary>The reminder on its day, and after it until it is done.</summary>
    public static string ReminderDue(int reminderId, DateOnly dueOn) =>
        string.Create(CultureInfo.InvariantCulture, $"{Reminder}-due-{reminderId}-{dueOn:yyyyMMdd}");

    // What the tyre season reminders are grouped as: winter tyres in autumn, summer tyres in spring (WEATHER_ENABLED).
    public const string TyreSeason = "tyre-season";

    /// <summary>The reminder to fit <paramref name="set"/>, one category per set so each season's is its own.</summary>
    public static string TyreSeasonFor(TyreSet set) => set switch
    {
        TyreSet.Winter => TyreSeason + "-winter",
        TyreSet.Summer => TyreSeason + "-summer",
        _ => throw new ArgumentOutOfRangeException(nameof(set), set, "All-season tyres have no season to remind of"),
    };

    // What the RDW categories below are grouped as: the Dutch registration's APK, recalls and insurance.
    public const string Rdw = "rdw";

    /// <summary>One per recall code, so each new recall is its own notification.</summary>
    public static string RdwRecall(string code) => $"rdw-recall-{code}";

    /// <summary>
    /// The APK notice <paramref name="days"/> days ahead. The expiry date is part of it, so next
    /// year's APK, or the right car's after a mistyped plate, is not held back by this one's.
    /// </summary>
    public static string RdwApkDue(int days, DateOnly expiresOn) =>
        string.Create(CultureInfo.InvariantCulture, $"rdw-apk-due-{days}-{expiresOn:yyyyMMdd}");

    public static string RdwApkExpired(DateOnly expiresOn) =>
        string.Create(CultureInfo.InvariantCulture, $"rdw-apk-expired-{expiresOn:yyyyMMdd}");

    // The RDW has no WAM (third-party liability) insurance on record for the car.
    public const string RdwUninsured = "rdw-uninsured";

    /// <summary>The types a user can switch off, as the frontend's notification checklist offers them.</summary>
    public static readonly IReadOnlySet<string> Groups = new HashSet<string>(StringComparer.Ordinal)
    {
        LowTyre, HighTyre, SlowPuncture, LowEv, ChargingComplete, ChargingInterrupted, NotPluggedIn, ChargeForDeparture, EngineStart, UnlockedParked, AutoLocked, DoorsOpenParked,
        WindowsOpenParked, RainWindowsOpen, FrostWarning, UnknownDriver, MovedParked, VehicleMessage, ClimateSchedule, ClimateScheduleSoon, ClimateRun, Low12V, LowFuel, GatewayLogin, DataStale,
        PlaceArrival, PlaceDeparture, FavouriteRoute, Maintenance, Reminder, TyreSeason, Rdw, WeeklySummary, MonthlySummary,
    };

    /// <summary>
    /// The types a device has to switch on rather than off. Every other type is wanted until the
    /// device says otherwise; a summary that arrives every week unasked would be noise, and would
    /// start arriving on every device the day an update brings it.
    /// </summary>
    public static readonly IReadOnlySet<string> OptInGroups = new HashSet<string>(StringComparer.Ordinal)
    {
        WeeklySummary, MonthlySummary,
    };

    /// <summary>
    /// The type <paramref name="category"/> is switched off as: itself, "maintenance" for the
    /// per-item maintenance categories, "reminder" for the driver's own, "rdw" for the RDW ones, "climate-run" for the climate run
    /// ones, "climate-schedule-soon" for the notices ahead of a climate schedule and "climate-schedule" for its others, or "tyre-season" for the two tyre reminders. Mirrors notificationCategoryId in the frontend.
    /// </summary>
    public static string? GroupOf(string? category) =>
        category switch
        {
            null => null,
            _ when category.StartsWith(Maintenance + "-", StringComparison.Ordinal) => Maintenance,
            _ when category.StartsWith(Reminder + "-", StringComparison.Ordinal) => Reminder,
            _ when category.StartsWith(Rdw + "-", StringComparison.Ordinal) => Rdw,
            _ when category.StartsWith(ClimateRun + "-", StringComparison.Ordinal) => ClimateRun,
            _ when category.StartsWith(ClimateScheduleSoon + "-", StringComparison.Ordinal) => ClimateScheduleSoon,
            ClimateScheduleStarted => ClimateSchedule,
            _ when category.StartsWith(TyreSeason + "-", StringComparison.Ordinal) => TyreSeason,
            _ when Groups.Contains(category) => category,
            _ => null,
        };

    /// <summary>
    /// Whether a device that switched off <paramref name="excludedGroups"/>, and switched on
    /// <paramref name="includedGroups"/>, wants a <paramref name="category"/> notification. One
    /// without a known type always goes out: the checklist offers no way to switch it off. An
    /// opt-in type goes out only once switched on. <paramref name="excludedForVehicle"/> is what
    /// the device also switched off for the car the notification is about, or null when it names
    /// no car: a type in either list stays out, so a type is wanted for a car only when neither
    /// the device nor that car has it off.
    /// </summary>
    public static bool IsWanted(
        string? category,
        IReadOnlyCollection<string> excludedGroups,
        IReadOnlyCollection<string>? includedGroups = null,
        IReadOnlyCollection<string>? excludedForVehicle = null) =>
        GroupOf(category) switch
        {
            null => true,
            var group when excludedForVehicle?.Contains(group) == true => false,
            var group when OptInGroups.Contains(group) => includedGroups?.Contains(group) == true,
            var group => !excludedGroups.Contains(group),
        };
}
