using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// What a car is fitted with, read from its configuration codes (the gateway's
/// info/configuration/* topics) by the rules saic-python-mqtt-gateway 0.14.0-rc5 uses
/// (src/vehicle_info.py). A code that is missing or unreadable keeps the equipment: some cars
/// leave codes out and still send the data.
/// </summary>
public static class VehicleEquipment
{
    /// <summary>The door positions, in the order of the DOOR and WINDOW codes' masks.</summary>
    public enum Door
    {
        Driver = 0,
        Passenger = 1,
        RearLeft = 2,
        RearRight = 3,
    }

    // The gateway's series code (vin_info.series), stored under its Home Assistant name.
    private const string SeriesKey = "hw_version";

    // Codes are matched exactly. The gateway also publishes every item under its name, and a name
    // can match another code apart from case ("Battery" is BType, "BATTERY" a different code).
    private const string DoorCode = "DOOR";
    private const string WindowCode = "WINDOW";
    private const string SunroofCode = "S35";
    private const string PowerTailgateCode = "CTRLBOOT";
    private const string HeatedSeatCode = "HeatedSeat";
    private const string SteeringWheelHeatingCode = "SWH";
    private const string BatteryHeatingNowCode = "BHI";

    /// <summary>The highest seat heating level there is: off, then three levels.</summary>
    public const int SeatHeatingLevelMax = 3;

    // The only series with a power tailgate when CTRLBOOT does not say: the MG S6 EV.
    private const string PowerTailgateSeries = "MIS3E";

    /// <summary>
    /// Whether the car has the door. DOOR is a four-character mask (driver, passenger, rear left,
    /// rear right) of 1s and 0s: the two-door Cyberster reports 1100.
    /// </summary>
    public static bool HasDoor(Vehicle v, Door door) => HasDoor(Config(v), door);

    /// <summary>
    /// Whether the car reports whether the window in the door is open. WINDOW is a mask like DOOR:
    /// the HS, MG S9 and MG4 Urban report 1111, the MG3 and ZS hybrid 1000 (the driver's window
    /// only), and the MG4, MG5, ZS EV, MG S5 and Cyberster 0000. Those still send a value for every
    /// window, but one that does not follow the window: an MG S5 reads three windows open for
    /// days while they are shut (issue #869).
    /// </summary>
    public static bool ReportsWindow(Vehicle v, Door door) => ReportsWindow(Config(v), door);

    /// <summary>
    /// Whether the car's codes say it has a sunroof. S35 is 0 without one and 3 on cars with one; a
    /// 2 on its own does not mean a sunroof either.
    /// </summary>
    public static bool ReportsSunroof(Vehicle v) => ReportsSunroof(Config(v));

    /// <summary>
    /// Whether the car has a sunroof: what the user set, else what the car reports. See
    /// <see cref="Vehicle.HasSunroof"/>.
    /// </summary>
    public static bool HasSunroof(Vehicle v) => HasSunroofBy(v, Config(v));

    /// <summary>
    /// Whether the car's codes say it has a power tailgate, as the iSmart app reads them: CTRLBOOT 2
    /// adds one and 0 removes it. Otherwise the series decides, and only the MG S6 EV (MIS3E) has
    /// one, not its long variant: the app drops " S" from the series and takes any "L" left as long.
    /// </summary>
    public static bool ReportsPowerTailgate(Vehicle v)
    {
        var config = Config(v);
        switch (config?.GetValueOrDefault(PowerTailgateCode)?.Trim())
        {
            case "2": return true;
            case "0": return false;
        }

        var series = (config?.GetValueOrDefault(SeriesKey) ?? "").Replace(" S", "", StringComparison.Ordinal);
        return series.Contains(PowerTailgateSeries, StringComparison.Ordinal) && !series.Contains('L', StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether the boot opens and closes remotely: what the user set, else what the car reports.
    /// See <see cref="Vehicle.HasPowerTailgate"/>.
    /// </summary>
    public static bool HasPowerTailgate(Vehicle v) => v.HasPowerTailgate ?? ReportsPowerTailgate(v);

    /// <summary>
    /// Whether the car's codes allow remote steering wheel heating: SWH 0 says the car has none (the
    /// HS, the MG3 and the ZS hybrid report it), 1 that it has. Without the code it is offered, as
    /// before: the Marvel R sends none and has no heated steering wheel, which is what the user's
    /// say is for. The gateway itself never reads the code and sends the command to any car.
    /// </summary>
    public static bool ReportsSteeringWheelHeating(Vehicle v) => ReportsSteeringWheelHeating(Config(v));

    /// <summary>
    /// Whether the steering wheel heating can be switched remotely: what the user set, else what
    /// the car reports. See <see cref="Vehicle.HasSteeringWheelHeating"/>.
    /// </summary>
    public static bool HasSteeringWheelHeating(Vehicle v) => HasSteeringWheelHeatingBy(v, Config(v));

    /// <summary>
    /// Whether the battery heating can be switched on now, rather than only on a schedule. BHI 0
    /// says it cannot: MG answers the gateway's ptcHeat call with a 500 on such a car (a Marvel R,
    /// issue #849), while its schedule (SBH 1) works. A plug-in HS reports BHI 1. Without the code
    /// it is offered, as before. The gateway itself never reads the code.
    /// </summary>
    public static bool CanHeatBatteryNow(Vehicle v) => CanHeatBatteryNow(Config(v));

    /// <summary>What the user said about the equipment: null while they never did.</summary>
    public static bool? Setting(Vehicle v, Equipment equipment) => equipment switch
    {
        Equipment.PowerTailgate => v.HasPowerTailgate,
        Equipment.SteeringWheelHeating => v.HasSteeringWheelHeating,
        Equipment.Sunroof => v.HasSunroof,
        _ => throw new ArgumentOutOfRangeException(nameof(equipment), equipment, null),
    };

    /// <summary>Records what the user said about the equipment.</summary>
    public static void Set(Vehicle v, Equipment equipment, bool fitted)
    {
        switch (equipment)
        {
            case Equipment.PowerTailgate:
                v.HasPowerTailgate = fitted;
                break;
            case Equipment.SteeringWheelHeating:
                v.HasSteeringWheelHeating = fitted;
                break;
            case Equipment.Sunroof:
                v.HasSunroof = fitted;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(equipment), equipment, null);
        }
    }

    /// <summary>
    /// The highest level the front seats' heating can be switched to remotely, 0 when it cannot be
    /// at all. HeatedSeat 1 is off and three levels, 2 is on and off only. The gateway sends no
    /// seat heating command for any other value: it logs "level not changed" and drops it, as MG
    /// offers no remote seat heating on that car (the Marvel R reports 0). The heaters may still
    /// work from inside the car. Without the code, all three levels are offered, as before.
    /// </summary>
    public static int SeatHeatingMaxLevel(Vehicle v) => SeatHeatingMaxLevel(Config(v));

    /// <summary>
    /// The snapshot with no reading for equipment the car does not have: a missing door and the
    /// window in it, a window the car does not report, a missing sunroof and steering wheel
    /// heating, so nothing shows them. Some cars report a fixed value for these (a sunroof always
    /// "open", a steering wheel always off). The snapshot itself is left alone, since it may be the
    /// cached one: a copy is returned when anything changes.
    /// </summary>
    public static TelemetrySnapshot WithoutMissingEquipment(TelemetrySnapshot snapshot, Vehicle v)
    {
        var config = Config(v);
        var hasSunroof = HasSunroofBy(v, config);
        var hasSteeringWheelHeating = HasSteeringWheelHeatingBy(v, config);
        var missingDoors = Enum.GetValues<Door>().Where(d => !HasDoor(config, d)).ToList();
        var unreportedWindows = Enum.GetValues<Door>().Where(d => !HasDoor(config, d) || !ReportsWindow(config, d)).ToList();
        if (hasSunroof && hasSteeringWheelHeating && unreportedWindows.Count == 0) return snapshot;

        var copy = snapshot.Clone();
        if (!hasSunroof) copy.SunRoofOpen = null;
        if (!hasSteeringWheelHeating) copy.SteeringWheelHeating = null;
        foreach (var door in missingDoors) ClearDoor(copy, door);
        foreach (var door in unreportedWindows) ClearWindow(copy, door);
        return copy;
    }

    private static void ClearDoor(TelemetrySnapshot s, Door door)
    {
        switch (door)
        {
            case Door.Driver: s.DriverDoorOpen = null; break;
            case Door.Passenger: s.PassengerDoorOpen = null; break;
            case Door.RearLeft: s.RearLeftDoorOpen = null; break;
            case Door.RearRight: s.RearRightDoorOpen = null; break;
        }
    }

    private static void ClearWindow(TelemetrySnapshot s, Door door)
    {
        switch (door)
        {
            case Door.Driver: s.DriverWindowOpen = null; break;
            case Door.Passenger: s.PassengerWindowOpen = null; break;
            case Door.RearLeft: s.RearLeftWindowOpen = null; break;
            case Door.RearRight: s.RearRightWindowOpen = null; break;
        }
    }

    private static Dictionary<string, string>? Config(Vehicle v) =>
        SafeJson.TryDeserialize<Dictionary<string, string>>(v.ConfigJson);

    private static bool HasDoor(Dictionary<string, string>? config, Door door) => MaskAllows(config, DoorCode, door);

    private static bool ReportsWindow(Dictionary<string, string>? config, Door door) => MaskAllows(config, WindowCode, door);

    // A four-character mask of 1s and 0s, one per door position. Missing or malformed keeps them all.
    private static bool MaskAllows(Dictionary<string, string>? config, string code, Door door)
    {
        var mask = config?.GetValueOrDefault(code)?.Trim() ?? "";
        if (mask.Length != 4 || mask.Any(c => c is not ('0' or '1'))) return true;
        return mask[(int)door] == '1';
    }

    private static int SeatHeatingMaxLevel(Dictionary<string, string>? config) =>
        config?.GetValueOrDefault(HeatedSeatCode)?.Trim() switch
        {
            null or "" or "1" => SeatHeatingLevelMax,
            "2" => 1,
            _ => 0,
        };

    private static bool HasSteeringWheelHeatingBy(Vehicle v, Dictionary<string, string>? config) =>
        v.HasSteeringWheelHeating ?? ReportsSteeringWheelHeating(config);

    private static bool ReportsSteeringWheelHeating(Dictionary<string, string>? config) =>
        config?.GetValueOrDefault(SteeringWheelHeatingCode)?.Trim() != "0";

    private static bool CanHeatBatteryNow(Dictionary<string, string>? config) =>
        config?.GetValueOrDefault(BatteryHeatingNowCode)?.Trim() != "0";

    private static bool HasSunroofBy(Vehicle v, Dictionary<string, string>? config) =>
        v.HasSunroof ?? ReportsSunroof(config);

    private static bool ReportsSunroof(Dictionary<string, string>? config) =>
        !int.TryParse(config?.GetValueOrDefault(SunroofCode)?.Trim(), out var value) || (value & ~2) != 0;
}
