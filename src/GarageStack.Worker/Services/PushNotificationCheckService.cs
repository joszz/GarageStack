using System.Globalization;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Services;
using GarageStack.Worker.Mqtt;
using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

public class PushNotificationCheckService(
    ILogger<PushNotificationCheckService> logger,
    IServiceScopeFactory scopeFactory,
    IPushSender pushSender,
    VehicleDefaults defaults,
    ParkedDepartures parkedDepartures,
    IStringLocalizer<NotificationStrings> strings,
    TimeProvider? clock = null) : PeriodicBackgroundService(logger)
{
    private DateTime UtcNow => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    private readonly NotificationCooldownGate _cooldownGate = new(NotificationCooldownGate.AlertCooldown);
    internal readonly VinStateTracker<bool?> _isChargingTracker = new();
    private readonly TimeSpan _parkingGrace = TimeSpan.FromMinutes(10);

    // The positions each check reads, in the order they are listed in an alert body. Tyres keep
    // their conventional abbreviations; door and window positions are localized by resource key.
    private static readonly (string Label, Func<TelemetrySnapshot, double?> Read)[] TyrePositions =
    [
        ("FL", s => s.TyrePressureFrontLeft),
        ("FR", s => s.TyrePressureFrontRight),
        ("RL", s => s.TyrePressureRearLeft),
        ("RR", s => s.TyrePressureRearRight),
    ];

    private static readonly (string ResourceKey, Func<TelemetrySnapshot, bool?> Read)[] DoorPositions =
    [
        ("PositionDriver", s => s.DriverDoorOpen),
        ("PositionPassenger", s => s.PassengerDoorOpen),
        ("PositionRearLeft", s => s.RearLeftDoorOpen),
        ("PositionRearRight", s => s.RearRightDoorOpen),
        ("PositionBoot", s => s.TrunkOpen),
        ("PositionBonnet", s => s.BonnetOpen),
    ];

    // Also read by WeatherAlertService, for rain on an open window. The sunroof is left out on
    // purpose: some cars report it open whatever it does.
    internal static readonly (string ResourceKey, Func<TelemetrySnapshot, bool?> Read)[] WindowPositions =
    [
        ("PositionDriver", s => s.DriverWindowOpen),
        ("PositionPassenger", s => s.PassengerWindowOpen),
        ("PositionRearLeft", s => s.RearLeftWindowOpen),
        ("PositionRearRight", s => s.RearRightWindowOpen),
    ];

    protected override string Name => "Push notification check";

    protected override TimeSpan InitialDelay => TimeSpan.FromMinutes(5);

    protected override TimeSpan Interval => TimeSpan.FromMinutes(5);

    protected override async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var vehicles = await scope.ServiceProvider.GetRequiredService<IVehicleRepository>().GetAllAsync(ct);
        await Isolated.ForEachAsync(vehicles, vehicle => CheckVehicleAsync(vehicle, ct), ct);
    }

    private async Task CheckVehicleAsync(Vehicle vehicle, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var telemetry = scope.ServiceProvider.GetRequiredService<ITelemetryRepository>();
        var vehicleRepo = scope.ServiceProvider.GetRequiredService<IVehicleRepository>();
        // Still needed directly for the notification-history lookup behind the cooldown gate.
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationRepository>();
        var places = scope.ServiceProvider.GetRequiredService<ICommutePlaceRepository>();
        var departures = scope.ServiceProvider.GetRequiredService<DepartureLookup>();
        var chargeUse = scope.ServiceProvider.GetRequiredService<IChargeUseSource>();

        var snapshot = await telemetry.GetMergedLatestAsync(vehicle.Id, ct);
        if (snapshot is null) return;

        var now = UtcNow;
        await Isolated.RunAllAsync(ct,
            () => CheckLevelsAsync(vehicle, snapshot, telemetry, notifications, now, ct),
            () => CheckParkedAsync(vehicle, snapshot, telemetry, vehicleRepo, notifications, now, ct),
            () => CheckPlugInAsync(vehicle, snapshot, places, notifications, now, ct),
            () => CheckChargeForDepartureAsync(vehicle, snapshot, departures, chargeUse, notifications, now, ct));
    }

    /// <summary>
    /// Warns the evening before the car usually leaves the saved place it is parked at when its
    /// charge is short of what that day's drives usually use (<see cref="ChargeForTomorrow"/>), once
    /// per departure. Not after a reminder to plug in this parking: that one said it already.
    /// </summary>
    internal async Task CheckChargeForDepartureAsync(
        Vehicle vehicle, TelemetrySnapshot snapshot, DepartureLookup departures, IChargeUseSource chargeUse,
        INotificationRepository notifications, DateTime now, CancellationToken ct)
    {
        if (vehicle is not { LastParkedAt: { } parkedAt }) return;
        if (!IsParked(snapshot) || snapshot is not { ChargerConnected: false, EvSocPercent: { } soc }) return;
        if (!VehicleTypeHelper.CanCharge(VehicleSettingsResolver.Resolve(vehicle, defaults).VehicleType)) return;

        // The server's own time zone, as the Worker's other daily rules go by: departures and the
        // days they fall on are learned per local day, and the time in the warning is on that clock.
        var zone = (clock ?? TimeProvider.System).LocalTimeZone;
        if (await parkedDepartures.NextAsync(vehicle, departures, zone, now, ct) is not { } next) return;
        if (!DepartureEve.InWindow(next.DepartureUtc, now)) return;
        var since = DepartureEve.WarnedSince(next.DepartureUtc);
        if (await notifications.WasSentSinceAsync(NotificationCategories.ChargeForDeparture, vehicle.Id, since, ct)) return;
        if (await notifications.WasSentSinceAsync(NotificationCategories.NotPluggedIn, vehicle.Id, parkedAt, ct)) return;

        var leavesLocal = TimeZoneInfo.ConvertTimeFromUtc(next.DepartureUtc, zone);
        var uses = await chargeUse.ChargeUseAsync(vehicle.Id, now - DeparturePattern.History - TimeSpan.FromDays(1), now, ct);
        if (ChargeForTomorrow.UsualUsePercent(uses, leavesLocal.DayOfWeek, zone, now) is not { } usual) return;
        if (!ChargeForTomorrow.IsShort(snapshot, usual)) return;

        var culture = CultureInfo.CurrentUICulture;
        var body = strings["ChargeForDepartureBody",
            culture.DateTimeFormat.GetDayName(leavesLocal.DayOfWeek), $"{usual:F0}", $"{soc:F0}", leavesLocal.ToString("t", culture)];
        await SendAsync(vehicle, [(NotificationCategories.ChargeForDeparture, strings["ChargeForDepartureTitle"], body)],
            notifications, ct, onceSince: since);
    }

    /// <summary>
    /// Reminds to plug in a car left at a saved place that asks for it, below that place's level
    /// (<see cref="PlugInReminder"/>), once per parking. It waits out the parking grace like the
    /// other parked alerts, which gives a driver time to plug in; a parked car stops being polled
    /// soon after, so the newest state the car sent is what counts.
    /// </summary>
    internal async Task CheckPlugInAsync(
        Vehicle vehicle, TelemetrySnapshot snapshot, ICommutePlaceRepository places, INotificationRepository notifications,
        DateTime now, CancellationToken ct)
    {
        if (vehicle is not { LastParkedAt: { } parkedAt, ParkedLatitude: { } lat, ParkedLongitude: { } lon }) return;
        if (!IsParked(snapshot) || IsWithinParkingGrace(parkedAt, now)) return;
        if (!VehicleTypeHelper.CanCharge(VehicleSettingsResolver.Resolve(vehicle, defaults).VehicleType)) return;
        if (PlugInReminder.PlaceAt(await places.ListAsync(vehicle.Id, ct), lat, lon) is not { } place) return;
        if (!PlugInReminder.IsDue(snapshot, place)) return;

        var title = PlaceTitles.For(place, strings, "NotPluggedInHomeTitle", "NotPluggedInWorkTitle", "NotPluggedInTitle");
        var body = strings["NotPluggedInBody", $"{snapshot.EvSocPercent:F0}"];
        await SendAsync(vehicle, [(NotificationCategories.NotPluggedIn, title, body)], notifications, ct, onceSince: parkedAt);
    }

    /// <summary>
    /// Warns about tyres, fuel and charge out of bounds, a charge that stopped, and a car gone
    /// quiet. Each warning goes out once per report: a car asleep overnight would otherwise be
    /// reported every hour on the one reading it last sent.
    /// </summary>
    internal async Task CheckLevelsAsync(
        Vehicle vehicle, TelemetrySnapshot snapshot, ITelemetryRepository telemetry, INotificationRepository notifications, DateTime now, CancellationToken ct)
    {
        // Each car's own levels, falling back to the deployment's.
        var settings = VehicleSettingsResolver.Resolve(vehicle, defaults);
        var vehicleType = settings.VehicleType;
        var charging = VehicleTypeHelper.CanCharge(vehicleType)
            ? await telemetry.GetNewestChargingReportAsync(vehicle.Id, ct)
            : null;
        var alerts = new List<(string key, string title, string body)>();
        CheckTyrePressure(snapshot, settings.Tyres, alerts);
        CheckEvSoc(snapshot, vehicleType, settings.Alerts, alerts);
        CheckFuelLevel(snapshot, vehicleType, settings.Alerts, alerts);
        // A stop the gateway only assumes is left for the car's next charge data to confirm: then the
        // alert goes out with the level the car really stopped at, or not at all if it still charges.
        if (snapshot.IsCharging != false || charging?.IsAssumedStop(snapshot.LastChargeStateAt) != true)
            CheckChargingStopped(snapshot, vehicle.Vin, vehicleType, charging?.StopReason, alerts);
        CheckDataStale(snapshot, now, alerts);
        if (alerts.Count == 0) return;

        await SendAsync(vehicle, alerts, notifications, ct, onceSince: NewestReportAt(snapshot));
    }

    /// <summary>
    /// When the car last reported, by the gateway's stamps on its polls. A message the broker
    /// replays on reconnect carries its old stamp, so it does not count as a new report the way
    /// the time its row was written would.
    /// </summary>
    internal static DateTime NewestReportAt(TelemetrySnapshot s) =>
        (s.LastVehicleStateAt, s.LastChargeStateAt) switch
        {
            ({ } vehicleState, { } chargeState) => vehicleState > chargeState ? vehicleState : chargeState,
            ({ } vehicleState, null) => vehicleState,
            (null, { } chargeState) => chargeState,
            _ => s.RecordedAt,
        };

    /// <summary>
    /// Warns about a car parked unlocked, with a door or window open, or with a low 12V battery,
    /// once its polls have shown it for a while. Every warning rests on the newest poll and goes
    /// out once for it: a car asleep overnight would otherwise be reported every hour on the one
    /// poll it last sent. A low 12V battery is warned about once per parking, and again only when
    /// it has dropped further (see <see cref="Low12VRewarnDropVolt"/>). A car that left the spot it
    /// parked on is warned about once per parking, unless its odometer says it was driven there.
    /// </summary>
    internal async Task CheckParkedAsync(
        Vehicle vehicle, TelemetrySnapshot snapshot, ITelemetryRepository telemetry, IVehicleRepository vehicles,
        INotificationRepository notifications, DateTime now, CancellationToken ct)
    {
        // The MQTT consumer records when the engine last stopped (it also sends the
        // engine-start push, the moment the car reports it). A car parked a moment ago is
        // being unloaded, not left open, so the parked alerts wait out a grace period.
        if (!IsParked(snapshot) || IsWithinParkingGrace(vehicle.LastParkedAt, now)) return;

        // Without what the car does not have or report, as the dashboard shows it: an MG4 or MG S5
        // sends a window value that does not follow the window (issue #869).
        var readings = (await telemetry.GetStatusReadingsAsync(vehicle.Id, ParkedProblem.ReadingsToWeigh, ct))
            .Select(r => r with { State = VehicleEquipment.WithoutMissingEquipment(r.State, vehicle) })
            .ToList();
        var alerts = new List<(string key, string title, string body)>();
        // Walk-away locking sends its own outcome: the car locked, or this alert when it did not.
        if (!AutoLockPolicy.HoldsUnlockedAlert(vehicle, readings))
            CheckUnlockedWhileParked(readings, alerts);
        CheckDoorsOpenWhileParked(readings, alerts);
        CheckWindowsOpenWhileParked(readings, alerts);
        if (alerts.Count > 0)
            await SendAsync(vehicle, alerts, notifications, ct, onceSince: readings[0].ArrivedAt);

        await CheckAuxBatteryOncePerParkingAsync(vehicle, readings, telemetry, notifications, ct);

        if (await ParkAfterUnseenDriveAsync(vehicle, telemetry, vehicles, now, ct)) return;

        var moved = new List<(string key, string title, string body)>();
        CheckMovedWhileParked(vehicle, snapshot, moved);
        if (moved.Count > 0)
            await SendAsync(vehicle, moved, notifications, ct, onceSince: vehicle.LastParkedAt);
    }

    // Further than a parked car's fix strays, nearer than a tow truck or a ferry takes it: the
    // margin an unseen drive is told from drift by, too.
    internal const double MovedWhileParkedMeters = UnseenTrip.MinGapMetres;

    /// <summary>
    /// A car seen standing well away from its parking spot, with its odometer up by about the
    /// distance, was driven there while no poll caught the engine running (see
    /// <see cref="UnseenTrip"/>). It is parked where its newest fix shows it, from that fix's time,
    /// and no warning goes out for the drive; the recorder saves the trip. A car towed or carried
    /// first and driven a little after does not count as driven, so it is still warned about.
    /// <para>
    /// No arrival push goes out for such a parking: the fix can be hours after the car arrived, and
    /// "arrived home" by then is news to nobody. And a drive with the engine unseen is no longer
    /// reported as a move, which also means a car driven off by someone else while the gateway slept
    /// is not, unless the gateway catches the engine start.
    /// </para>
    /// </summary>
    /// <returns>Whether the car was parked anew.</returns>
    internal async Task<bool> ParkAfterUnseenDriveAsync(
        Vehicle vehicle, ITelemetryRepository telemetry, IVehicleRepository vehicles, DateTime now, CancellationToken ct)
    {
        if (vehicle is not { LastParkedAt: { } parkedAt, ParkedLatitude: { } parkedLat, ParkedLongitude: { } parkedLon }) return false;

        // The newest fix with the speed of its own poll: the merged snapshot's position, speed and
        // engine state can each come from a different one. A car moving in it is not parked yet.
        if (await telemetry.GetLastGpsFixBeforeAsync(vehicle.Id, now, ct) is not { Speed: not > 0 } seen
            || seen.RecordedAt <= parkedAt)
            return false;

        var gapKm = GeoHelper.Haversine(parkedLat, parkedLon, seen.Latitude, seen.Longitude);
        if (gapKm * 1000 < UnseenTrip.MinGapMetres) return false;

        // Read once the car had stood for as long as it takes to end a trip, as it reports its
        // final mileage a poll or two after it stops, and with the fix's own poll.
        var atParking = await telemetry.GetOdometerAtAsync(vehicle.Id, parkedAt + TripSegmenter.ParkThreshold, ct);
        var atSeen = await telemetry.GetOdometerAtAsync(vehicle.Id, seen.RecordedAt + TripRecorder.SettleTime, ct);
        if (!UnseenTrip.OdometerConfirms(gapKm, atParking, atSeen)) return false;

        await vehicles.SetParkedAsync(vehicle.Id, seen.RecordedAt, seen.Latitude, seen.Longitude, ct);
        logger.LogInformation(
            "Vehicle {VehicleId} was driven {Gap:F1} km unseen ({Before} to {After} km since it parked); parked where it was seen",
            vehicle.Id, gapKm, atParking, atSeen);
        return true;
    }

    /// <summary>
    /// Warns when the car reports a position well away from where it parked while the engine stayed
    /// off: towed, lifted onto a truck, or taken on a ferry. A car only says where it is when it
    /// reports, so the warning comes with its first report after the move.
    /// </summary>
    internal void CheckMovedWhileParked(Vehicle vehicle, TelemetrySnapshot snapshot, List<(string, string, string)> alerts)
    {
        if (vehicle is not { ParkedLatitude: { } parkedLat, ParkedLongitude: { } parkedLon }) return;
        if (snapshot is not { Latitude: { } lat, Longitude: { } lon }) return;

        var meters = GeoHelper.Haversine(parkedLat, parkedLon, lat, lon) * 1000;
        if (meters < MovedWhileParkedMeters) return;

        // In the notification's language, as its words are: 1,2 km in Dutch.
        var distance = (meters / 1000).ToString("F1", CultureInfo.CurrentUICulture);
        alerts.Add((NotificationCategories.MovedParked, strings["MovedParkedTitle"], strings["MovedParkedBody", distance]));
    }

    // With onceSince, an alert is held back when one of its kind already went out after that moment.
    private async Task SendAsync(
        Vehicle vehicle, List<(string key, string title, string body)> alerts, INotificationRepository notifications, CancellationToken ct, DateTime? onceSince = null)
    {
        foreach (var (key, title, body) in alerts)
        {
            if (onceSince is { } since && await notifications.WasSentSinceAsync(key, vehicle.Id, since, ct))
                continue;

            // VehicleId is included in the DB check so one vehicle's alert cannot suppress
            // another vehicle's same-category alert.
            var shouldNotify = await _cooldownGate.ShouldNotifyAsync(vehicle.Vin, vehicle.Id, key, notifications, ct);
            if (!shouldNotify) continue;

            await pushSender.SendToAllAsync(title, body, ct, key, vehicle.Id);
            logger.LogInformation("Push sent: {Vin}/{Key} - {Title}", LogRedaction.Vin(vehicle.Vin), key, title);
        }
    }

    internal void CheckTyrePressure(TelemetrySnapshot s, TyrePressureThresholds tyrePressureThresholds, List<(string, string, string)> alerts)
    {
        var low = TyrePositions
            .Where(p => p.Read(s) is { } bar && bar < tyrePressureThresholds.LowBar)
            .Select(p => p.Label)
            .ToList();
        if (low.Count > 0)
            alerts.Add((NotificationCategories.LowTyre, strings["LowTyreTitle"], strings["LowTyreBody", string.Join(", ", low)]));

        var high = TyrePositions
            .Where(p => p.Read(s) is { } bar && bar > tyrePressureThresholds.HighBar)
            .Select(p => p.Label)
            .ToList();
        if (high.Count > 0)
            alerts.Add((NotificationCategories.HighTyre, strings["HighTyreTitle"], strings["HighTyreBody", string.Join(", ", high)]));
    }

    internal void CheckEvSoc(TelemetrySnapshot s, string vehicleType, AlertThresholds alertThresholds, List<(string, string, string)> alerts)
    {
        if (!VehicleTypeHelper.CanCharge(vehicleType)) return;
        if (s.EvSocPercent is { } soc && soc < alertThresholds.LowEvPercent)
            alerts.Add((NotificationCategories.LowEv, strings["LowEvTitle"], strings["LowEvBody", $"{soc:F0}"]));
    }

    // A car without a combustion engine can still report a fuel level of zero.
    internal void CheckFuelLevel(TelemetrySnapshot s, string vehicleType, AlertThresholds alertThresholds, List<(string, string, string)> alerts)
    {
        if (!VehicleTypeHelper.HasCombustionEngine(vehicleType)) return;
        if (s.FuelLevelPercent is { } fuel && fuel < alertThresholds.LowFuelPercent)
            alerts.Add((NotificationCategories.LowFuel, strings["LowFuelTitle"], strings["LowFuelBody", $"{fuel:F0}"]));
    }

    /// <summary>
    /// Warns when the car has gone quiet for longer than the gateway's daily poll of a sleeping
    /// car explains: the MG session has lapsed, the gateway is down, or the car is out of reach.
    /// Fresh data moves the newest report on and re-arms it.
    /// </summary>
    internal void CheckDataStale(TelemetrySnapshot s, DateTime now, List<(string, string, string)> alerts)
    {
        // Deployment-wide: how often the gateway polls is not a property of one car.
        var staleDataHours = defaults.Alerts.StaleDataHours;
        if (staleDataHours <= 0) return;

        var silentFor = now - NewestReportAt(s);
        if (silentFor.TotalHours < staleDataHours) return;

        alerts.Add((NotificationCategories.DataStale, strings["DataStaleTitle"], strings["DataStaleBody", $"{silentFor.TotalHours:F0}"]));
    }

    /// <summary>
    /// Tells a finished charge from one the car broke off. A fault the car names is reported
    /// whatever the cable says, since a plug not fully in can read as no cable at all; without one,
    /// a stop with the cable still in is a finished charge, and one without it was unplugged by
    /// whoever is standing at the car.
    /// </summary>
    internal void CheckChargingStopped(
        TelemetrySnapshot s, string vin, string vehicleType, string? stopReason, List<(string, string, string)> alerts)
    {
        if (!VehicleTypeHelper.CanCharge(vehicleType)) return;
        if (s.IsCharging is null) return;

        var current = s.IsCharging.Value;
        var hadPrevious = _isChargingTracker.TryUpdate(vin, current, out var previous);

        if (BoolTransitionDetector.Detect(hadPrevious, previous, current) != StateTransition.TurnedOff)
            return;

        if (GatewayChargingStopReason.IsFault(stopReason))
        {
            var reason = strings[GatewayChargingStopReason.ResourceKey(stopReason!)].Value;
            var body = s.EvSocPercent is not null
                ? strings["ChargingInterruptedBodyWithSoc", reason, $"{s.EvSocPercent:F0}"]
                : strings["ChargingInterruptedBody", reason];
            alerts.Add((NotificationCategories.ChargingInterrupted, strings["ChargingInterruptedTitle"], body));
        }
        else if (s.ChargerConnected == true)
        {
            var body = s.EvSocPercent is not null
                ? strings["ChargingCompleteBodyWithSoc", $"{s.EvSocPercent:F0}"]
                : strings["ChargingCompleteBody"];
            alerts.Add((NotificationCategories.ChargingComplete, strings["ChargingCompleteTitle"], body));
        }
    }

    internal bool IsWithinParkingGrace(DateTime? lastParkedAt, DateTime now) =>
        lastParkedAt is { } parkedAt && now - parkedAt < _parkingGrace;

    private static bool IsParked(TelemetrySnapshot s)
        => s.EngineRunning == false;

    internal void CheckUnlockedWhileParked(IReadOnlyList<StatusReading> readings, List<(string, string, string)> alerts)
    {
        if (ParkedProblem.Persists(readings, s => s.IsLocked is false))
            alerts.Add((NotificationCategories.UnlockedParked, strings["UnlockedParkedTitle"], strings["UnlockedParkedBody"]));
    }

    // While the car is on, the traction battery tops the 12V battery up, so only a parked car's
    // voltage says how the battery is doing. Several polls in a row keep one dip from counting.
    internal void CheckAuxBatteryWhileParked(IReadOnlyList<StatusReading> readings, AlertThresholds alertThresholds, List<(string, string, string)> alerts)
    {
        if (readings is not [{ State.BatteryVoltage: { } newest }, ..]) return;

        var sustained = AuxBattery.SustainedVoltage(readings.Select(r => new AuxBatteryReading(r.ArrivedAt, r.State.BatteryVoltage)));
        if (sustained is null || sustained >= alertThresholds.AuxBatteryLowVolt) return;

        var voltage = newest.ToString("0.0", CultureInfo.CurrentUICulture);
        alerts.Add((NotificationCategories.Low12V, strings["Low12VTitle"], strings["Low12VBody", voltage]));
    }

    /// <summary>
    /// How far the 12V battery has to drop below the voltage it was last warned about, in the same
    /// parking, before it is warned about again. A battery that stays low in the cold is news once;
    /// one that keeps draining is news again. The dashboard's card turns from amber to red as far
    /// below the warning level (AUX_BATTERY_VERY_LOW_DROP_VOLT in useAuxBatteryWarning.ts).
    /// </summary>
    internal const double Low12VRewarnDropVolt = 0.3;

    // A car seen parking is warned about once from then; one never seen parking, once per poll.
    private async Task CheckAuxBatteryOncePerParkingAsync(
        Vehicle vehicle, IReadOnlyList<StatusReading> readings, ITelemetryRepository telemetry,
        INotificationRepository notifications, CancellationToken ct)
    {
        var alerts = new List<(string key, string title, string body)>();
        CheckAuxBatteryWhileParked(readings, VehicleSettingsResolver.Resolve(vehicle, defaults).Alerts, alerts);
        if (alerts.Count == 0) return;

        var parkingStart = vehicle.LastParkedAt ?? readings[0].ArrivedAt;
        if (await notifications.GetLastSentAtAsync(NotificationCategories.Low12V, vehicle.Id, parkingStart, ct) is { } warnedAt)
        {
            var warnedAbout = await telemetry.GetBatteryVoltageAtAsync(vehicle.Id, warnedAt, ct);
            if (!HasDroppedFurther(readings[0].State.BatteryVoltage!.Value, warnedAbout)) return;
        }

        await SendAsync(vehicle, alerts, notifications, ct);
    }

    // Rounded to the tenth the alert shows, so 12.0 to 11.7 counts as the 0.3 it reads as.
    internal static bool HasDroppedFurther(double voltage, double? warnedAbout) =>
        warnedAbout is { } before && Math.Round(before - voltage, 1) >= Low12VRewarnDropVolt;

    internal void CheckDoorsOpenWhileParked(IReadOnlyList<StatusReading> readings, List<(string, string, string)> alerts) =>
        CheckOpenWhileParked(readings, DoorPositions, alerts, NotificationCategories.DoorsOpenParked, "DoorsOpenTitle", "DoorsOpenBody");

    internal void CheckWindowsOpenWhileParked(IReadOnlyList<StatusReading> readings, List<(string, string, string)> alerts) =>
        CheckOpenWhileParked(readings, WindowPositions, alerts, NotificationCategories.WindowsOpenParked, "WindowsOpenTitle", "WindowsOpenBody");

    // The body names what the newest poll shows open: a door shut since the first poll is not listed.
    private void CheckOpenWhileParked(
        IReadOnlyList<StatusReading> readings,
        (string ResourceKey, Func<TelemetrySnapshot, bool?> Read)[] positions,
        List<(string, string, string)> alerts,
        string category,
        string titleKey,
        string bodyKey)
    {
        if (!ParkedProblem.Persists(readings, s => positions.Any(p => p.Read(s) == true))) return;

        var open = OpenPositions(readings[0].State, positions);
        alerts.Add((category, strings[titleKey], strings[bodyKey, string.Join(", ", open)]));
    }

    private List<string> OpenPositions(TelemetrySnapshot s, (string ResourceKey, Func<TelemetrySnapshot, bool?> Read)[] positions) =>
        positions
            .Where(p => p.Read(s) == true)
            .Select(p => strings[p.ResourceKey].Value)
            .ToList();
}
