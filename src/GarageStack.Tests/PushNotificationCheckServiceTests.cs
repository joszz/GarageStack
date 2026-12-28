using System.Globalization;
using GarageStack.Core.Configuration;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

// FakePushSender / FakeServiceScopeFactory live in WorkerTestFakes.cs.

public class PushNotificationCheckServiceTests
{
    private static PushNotificationCheckService CreateService(
        TyrePressureThresholds? thresholds = null, FakePushSender? push = null, AlertThresholds? alertThresholds = null) =>
        new(
            NullLogger<PushNotificationCheckService>.Instance,
            new FakeServiceScopeFactory(),
            push ?? new FakePushSender(),
            new VehicleDefaults(
                thresholds ?? TyrePressureThresholds.Default,
                alertThresholds ?? AlertThresholds.Default,
                HvBatteryCapacity.Unknown),
            new ParkedDepartures(),
            WorkerLocalizer.Notifications());

    private static TelemetrySnapshot Parked(Action<TelemetrySnapshot>? configure = null)
    {
        var s = new TelemetrySnapshot { EngineRunning = false };
        configure?.Invoke(s);
        return s;
    }

    private static TelemetrySnapshot Locked(Action<TelemetrySnapshot>? configure = null) =>
        Parked(s => { s.IsLocked = true; configure?.Invoke(s); });

    private static TelemetrySnapshot Unlocked(Action<TelemetrySnapshot>? configure = null) =>
        Parked(s => { s.IsLocked = false; configure?.Invoke(s); });

    private static readonly DateTime ParkedAt = new(2026, 9, 23, 14, 57, 0, DateTimeKind.Utc);

    // The gateway's polls after the car parks, two and a half minutes apart. Written oldest first
    // and handed over newest first, the way the repository returns them.
    private static List<StatusReading> Polls(params TelemetrySnapshot[] oldestFirst) =>
        [.. oldestFirst.Select((state, i) => new StatusReading(ParkedAt.AddSeconds(150 * i), state)).Reverse()];

    // ---------------------------------------------------------------------------
    // Parking grace: the MQTT consumer records when the engine stopped
    // ---------------------------------------------------------------------------

    [Fact]
    public void ParkingGrace_CoversTheTenMinutesAfterTheEngineStopped()
    {
        var svc = CreateService();
        var now = DateTime.UtcNow;

        Assert.True(svc.IsWithinParkingGrace(now.AddMinutes(-9), now));
        Assert.False(svc.IsWithinParkingGrace(now.AddMinutes(-11), now));
    }

    [Fact]
    public void ParkingGrace_WithoutARecordedStop_DoesNotHoldAlertsBack()
    {
        Assert.False(CreateService().IsWithinParkingGrace(null, DateTime.UtcNow));
    }

    // ---------------------------------------------------------------------------
    // Parked checks: a problem counts once the polls keep showing it
    // ---------------------------------------------------------------------------

    [Fact]
    public void CheckUnlockedWhileParked_UnlockedOnEveryPoll_FiresAlert()
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckUnlockedWhileParked(Polls(Unlocked(), Unlocked(), Unlocked(), Unlocked(), Unlocked()), alerts);

        Assert.Equal("unlocked-parked", Assert.Single(alerts).Item1);
    }

    [Fact]
    public void CheckUnlockedWhileParked_Locked_NoAlert()
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckUnlockedWhileParked(Polls(Locked(), Locked(), Locked(), Locked()), alerts);

        Assert.Empty(alerts);
    }

    // Locked on the way out, then caught on the last poll by the driver coming back for something:
    // the car sleeps on that poll until the next drive.
    [Fact]
    public void ParkedChecks_DriverBackAtTheCarOnTheLastPoll_NoAlert()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();
        var polls = Polls(
            Unlocked(s => s.DriverDoorOpen = true), Locked(), Locked(), Locked(), Unlocked(s => s.DriverDoorOpen = true));

        svc.CheckUnlockedWhileParked(polls, alerts);
        svc.CheckDoorsOpenWhileParked(polls, alerts);

        Assert.Empty(alerts);
    }

    [Fact]
    public void CheckDoorsOpenWhileParked_OpenOnEveryPoll_AlertListsTheDoorsOpenNow()
    {
        var alerts = new List<(string, string, string)>();
        void DriverAndBoot(TelemetrySnapshot s) { s.DriverDoorOpen = true; s.TrunkOpen = true; }

        CreateService().CheckDoorsOpenWhileParked(
            Polls(Unlocked(DriverAndBoot), Unlocked(DriverAndBoot), Unlocked(DriverAndBoot), Unlocked(s => s.TrunkOpen = true)),
            alerts);

        var (category, _, body) = Assert.Single(alerts);
        Assert.Equal("doors-open-parked", category);
        Assert.Contains("boot", body);
        Assert.DoesNotContain("driver", body);
    }

    [Fact]
    public void CheckWindowsOpenWhileParked_OpenOnEveryPoll_FiresAlert()
    {
        var alerts = new List<(string, string, string)>();
        void DriverWindow(TelemetrySnapshot s) => s.DriverWindowOpen = true;

        CreateService().CheckWindowsOpenWhileParked(
            Polls(Locked(DriverWindow), Locked(DriverWindow), Locked(DriverWindow), Locked(DriverWindow)), alerts);

        Assert.Equal("windows-open-parked", Assert.Single(alerts).Item1);
    }

    // ---------------------------------------------------------------------------
    // CheckParkedAsync: the grace period, and one alert per poll
    // ---------------------------------------------------------------------------

    private static AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    // A car left unlocked at parkedAt: the gateway polled it every two and a half minutes for
    // the next ten, then let it sleep.
    private static async Task<(Vehicle Vehicle, DateTime LastPollAt)> LeftUnlockedAsync(
        AppDbContext db, DateTime parkedAt, CancellationToken ct, int polls = 5,
        string? configJson = null, bool windowsOpen = false)
    {
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001", LastParkedAt = parkedAt, ConfigJson = configJson };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var pollTimes = Enumerable.Range(0, polls).Select(i => parkedAt.AddSeconds(150 * i)).ToList();
        db.TelemetrySnapshots.AddRange(pollTimes.Select(at => new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = at,
            LastVehicleStateAt = at,
            IsLocked = false,
            EngineRunning = false,
            PassengerWindowOpen = windowsOpen,
            RearLeftWindowOpen = windowsOpen,
        }));
        await db.SaveChangesAsync(ct);

        return (vehicle, pollTimes[^1]);
    }

    [Fact]
    public async Task CheckParkedAsync_LeftUnlocked_SendsTheAlert()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var (vehicle, _) = await LeftUnlockedAsync(db, now.AddHours(-1), ct);
        var push = new FakePushSender();

        await CreateService(push: push).CheckParkedAsync(vehicle, Parked(), new TelemetryRepository(db), new VehicleRepository(db), new NotificationRepository(db), now, ct);

        Assert.Equal("unlocked-parked", Assert.Single(push.Sent).Category);
    }

    // Walk-away locking sends its own outcome: the car locked, or this alert when it did not.
    [Fact]
    public async Task CheckParkedAsync_LeftUnlockedWithWalkAwayLocking_LeavesTheAlertToIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var (vehicle, _) = await LeftUnlockedAsync(db, now.AddHours(-1), ct);
        vehicle.AutoLock = new AutoLockRule { VehicleId = vehicle.Id, Enabled = true };
        var push = new FakePushSender();

        await CreateService(push: push).CheckParkedAsync(vehicle, Parked(), new TelemetryRepository(db), new VehicleRepository(db), new NotificationRepository(db), now, ct);

        Assert.Empty(push.Sent);
    }

    // WINDOW 0000: the car sends window values that do not follow the windows (issue #869), so
    // they warn about nothing. With 1111 the same readings do.
    [Theory]
    [InlineData("0000", false)]
    [InlineData("1111", true)]
    public async Task CheckParkedAsync_WindowsOpen_WarnsOnlyWhenTheCarReportsThem(string windowMask, bool warns)
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var (vehicle, _) = await LeftUnlockedAsync(
            db, now.AddHours(-1), ct, configJson: $$"""{"WINDOW":"{{windowMask}}"}""", windowsOpen: true);
        var push = new FakePushSender();

        await CreateService(push: push).CheckParkedAsync(vehicle, Parked(), new TelemetryRepository(db), new VehicleRepository(db), new NotificationRepository(db), now, ct);

        Assert.Equal(warns, push.Sent.Any(p => p.Category == "windows-open-parked"));
        Assert.Contains(push.Sent, p => p.Category == "unlocked-parked");
    }

    // The overnight case: the alert went out after the car's last poll, over an hour ago, and the
    // car has sent nothing since. The cooldown has run out, but there is nothing new to report.
    [Fact]
    public async Task CheckParkedAsync_AlreadyAlertedOnTheLastPoll_SendsNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var (vehicle, lastPollAt) = await LeftUnlockedAsync(db, now.AddHours(-3), ct);
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Car unlocked",
            Category = NotificationCategories.UnlockedParked,
            VehicleId = vehicle.Id,
            CreatedAt = lastPollAt.AddMinutes(2),
        });
        await db.SaveChangesAsync(ct);
        var push = new FakePushSender();

        await CreateService(push: push).CheckParkedAsync(vehicle, Parked(), new TelemetryRepository(db), new VehicleRepository(db), new NotificationRepository(db), now, ct);

        Assert.Empty(push.Sent);
    }

    [Fact]
    public async Task CheckParkedAsync_WithinTheParkingGrace_SendsNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var (vehicle, _) = await LeftUnlockedAsync(db, now.AddMinutes(-8), ct, polls: 4);
        var push = new FakePushSender();

        await CreateService(push: push).CheckParkedAsync(vehicle, Parked(), new TelemetryRepository(db), new VehicleRepository(db), new NotificationRepository(db), now, ct);

        Assert.Empty(push.Sent);
    }

    [Fact]
    public async Task CheckParkedAsync_EngineRunning_SendsNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var (vehicle, _) = await LeftUnlockedAsync(db, now.AddHours(-1), ct);
        var push = new FakePushSender();

        await CreateService(push: push).CheckParkedAsync(
            vehicle, new TelemetrySnapshot { EngineRunning = true }, new TelemetryRepository(db), new VehicleRepository(db), new NotificationRepository(db), now, ct);

        Assert.Empty(push.Sent);
    }

    // ---------------------------------------------------------------------------
    // CheckChargingStopped: BEV/PHEV only, transition detection
    // ---------------------------------------------------------------------------

    [Fact]
    public void CheckChargingStopped_TransitionToNotCharging_CableConnected_FiresAlert()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = true, ChargerConnected = true }, "VIN1", "bev", null, alerts);
        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = false, ChargerConnected = true }, "VIN1", "bev", null, alerts);

        Assert.Single(alerts);
        Assert.Equal("charging-complete", alerts[0].Item1);
    }

    [Fact]
    public void CheckChargingStopped_IncludesSocInBody_WhenAvailable()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = true, ChargerConnected = true }, "VIN1", "bev", null, alerts);
        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = false, ChargerConnected = true, EvSocPercent = 98 }, "VIN1", "bev", null, alerts);

        Assert.Contains("98%", alerts[0].Item3);
    }

    [Fact]
    public void CheckChargingStopped_CableDisconnected_NoAlert()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = true, ChargerConnected = true }, "VIN1", "bev", null, alerts);
        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = false, ChargerConnected = false }, "VIN1", "bev", null, alerts);

        Assert.Empty(alerts);
    }

    [Fact]
    public void CheckChargingStopped_HevVehicle_NoAlert()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = true, ChargerConnected = true }, "VIN1", "hev", null, alerts);
        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = false, ChargerConnected = true }, "VIN1", "hev", null, alerts);

        Assert.Empty(alerts);
    }

    [Fact]
    public void CheckChargingStopped_PhevVehicle_FiresAlert()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = true, ChargerConnected = true }, "VIN1", "phev", null, alerts);
        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = false, ChargerConnected = true }, "VIN1", "phev", null, alerts);

        Assert.Single(alerts);
        Assert.Equal("charging-complete", alerts[0].Item1);
    }

    [Fact]
    public void CheckChargingStopped_FirstObservation_NoAlert()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = false, ChargerConnected = true }, "VIN1", "bev", null, alerts);

        Assert.Empty(alerts);
    }

    [Fact]
    public void CheckChargingStopped_MultipleVins_TrackedIndependently()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = true, ChargerConnected = true }, "VIN1", "bev", null, alerts);
        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = true, ChargerConnected = true }, "VIN2", "bev", null, alerts);
        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = false, ChargerConnected = true }, "VIN1", "bev", null, alerts);

        Assert.Single(alerts);
        Assert.Equal("charging-complete", alerts[0].Item1);
    }

    // A charge the car broke off: the stop reason comes from the poll that showed it stop.
    private static List<(string, string, string)> StopCharging(string? stopReason, bool? cableConnected)
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();
        svc.CheckChargingStopped(new TelemetrySnapshot { IsCharging = true, ChargerConnected = true }, "VIN1", "bev", null, alerts);
        svc.CheckChargingStopped(
            new TelemetrySnapshot { IsCharging = false, ChargerConnected = cableConnected, EvSocPercent = 64 }, "VIN1", "bev", stopReason, alerts);
        return alerts;
    }

    [Fact]
    public void CheckChargingStopped_FaultTheCarNames_ReportsItAsInterrupted()
    {
        var (category, _, body) = Assert.Single(StopCharging("CHARGER_PORT_OVER_TEMPERATURE", cableConnected: true));

        Assert.Equal("charging-interrupted", category);
        Assert.Contains("too hot", body);
        Assert.Contains("64%", body);
    }

    // A plug not fully in can read as no cable at all, and that is exactly when it matters.
    [Fact]
    public void CheckChargingStopped_FaultWithTheCableReadAsOut_IsStillReported()
    {
        Assert.Equal("charging-interrupted", Assert.Single(StopCharging("CHARGING_GUN_NOT_PROPERLY_PLUGGED_IN", cableConnected: false)).Item1);
    }

    [Theory]
    [InlineData("OTHER_REASON")]
    [InlineData("UNKNOWN 9")]
    public void CheckChargingStopped_ReasonNotKnownToBeAFault_ReadsAsComplete(string stopReason)
    {
        Assert.Equal("charging-complete", Assert.Single(StopCharging(stopReason, cableConnected: true)).Item1);
    }

    [Fact]
    public void CheckChargingStopped_UnpluggedWithoutAFault_SendsNothing()
    {
        Assert.Empty(StopCharging(null, cableConnected: false));
    }

    // ---------------------------------------------------------------------------
    // CheckTyrePressure: configurable low/high thresholds
    // ---------------------------------------------------------------------------

    [Fact]
    public void CheckTyrePressure_BelowDefaultLow_FiresLowAlert()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        svc.CheckTyrePressure(new TelemetrySnapshot { TyrePressureFrontLeft = 2.0 }, TyrePressureThresholds.Default, alerts);

        Assert.Single(alerts);
        Assert.Equal("low-tyre", alerts[0].Item1);
        Assert.Contains("FL", alerts[0].Item3);
    }

    [Fact]
    public void CheckTyrePressure_AboveDefaultHigh_FiresHighAlert()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        svc.CheckTyrePressure(new TelemetrySnapshot { TyrePressureRearRight = 3.5 }, TyrePressureThresholds.Default, alerts);

        Assert.Single(alerts);
        Assert.Equal("high-tyre", alerts[0].Item1);
        Assert.Contains("RR", alerts[0].Item3);
    }

    [Fact]
    public void CheckTyrePressure_WithinDefaultRange_NoAlert()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        svc.CheckTyrePressure(new TelemetrySnapshot { TyrePressureFrontLeft = 2.5 }, TyrePressureThresholds.Default, alerts);

        Assert.Empty(alerts);
    }

    [Fact]
    public void CheckTyrePressure_UsesConfiguredThresholds_NotHardcodedDefaults()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        // 2.3 bar is above the default 2.2 low bar (would not alert with defaults), but below
        // the configured 2.4 low bar here.
        svc.CheckTyrePressure(new TelemetrySnapshot { TyrePressureFrontLeft = 2.3 }, new TyrePressureThresholds(LowBar: 2.4, GoodBar: 2.55, HighBar: 2.7), alerts);

        Assert.Single(alerts);
        Assert.Equal("low-tyre", alerts[0].Item1);
    }

    // ---------------------------------------------------------------------------
    // CheckEvSoc and CheckFuelLevel: configurable levels, per drivetrain
    // ---------------------------------------------------------------------------

    [Fact]
    public void CheckEvSoc_BelowTheConfiguredLevel_FiresAlert()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        // 25 % is above the default 20 % (no alert with defaults) but below the configured 30 %.
        svc.CheckEvSoc(new TelemetrySnapshot { EvSocPercent = 25 }, "bev", AlertThresholds.Default with { LowEvPercent = 30 }, alerts);

        Assert.Equal("low-ev", Assert.Single(alerts).Item1);
    }

    [Fact]
    public void CheckEvSoc_ThresholdZero_NeverFires()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        svc.CheckEvSoc(new TelemetrySnapshot { EvSocPercent = 0 }, "bev", AlertThresholds.Default with { LowEvPercent = 0 }, alerts);

        Assert.Empty(alerts);
    }

    [Theory]
    [InlineData("hev")]
    [InlineData("phev")]
    public void CheckFuelLevel_CarThatBurnsFuel_BelowTheLevel_FiresAlertWithTheLevel(string vehicleType)
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckFuelLevel(new TelemetrySnapshot { FuelLevelPercent = 9 }, vehicleType, AlertThresholds.Default, alerts);

        var (category, _, body) = Assert.Single(alerts);
        Assert.Equal("low-fuel", category);
        Assert.Contains("9%", body);
    }

    [Fact]
    public void CheckFuelLevel_AtTheLevel_NoAlert()
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckFuelLevel(new TelemetrySnapshot { FuelLevelPercent = 15 }, "hev", AlertThresholds.Default, alerts);

        Assert.Empty(alerts);
    }

    // A full EV can report a fuel level of zero, and a car not yet detected has no known tank.
    [Theory]
    [InlineData("bev")]
    [InlineData("unknown")]
    public void CheckFuelLevel_CarWithoutAKnownTank_NoAlert(string vehicleType)
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckFuelLevel(new TelemetrySnapshot { FuelLevelPercent = 0 }, vehicleType, AlertThresholds.Default, alerts);

        Assert.Empty(alerts);
    }

    // ---------------------------------------------------------------------------
    // CheckDataStale and NewestReportAt: the gateway's poll stamps
    // ---------------------------------------------------------------------------

    private static readonly DateTime Now = new(2026, 10, 11, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void NewestReportAt_TakesTheLaterOfTheTwoPollStamps()
    {
        var s = new TelemetrySnapshot { RecordedAt = Now, LastVehicleStateAt = Now.AddHours(-5), LastChargeStateAt = Now.AddHours(-3) };

        Assert.Equal(Now.AddHours(-3), PushNotificationCheckService.NewestReportAt(s));
    }

    [Fact]
    public void NewestReportAt_WithoutPollStamps_FallsBackToWhenTheRowWasWritten()
    {
        Assert.Equal(Now, PushNotificationCheckService.NewestReportAt(new TelemetrySnapshot { RecordedAt = Now }));
    }

    [Fact]
    public void CheckDataStale_SilentLongerThanTheThreshold_FiresAlertWithTheHours()
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckDataStale(new TelemetrySnapshot { LastVehicleStateAt = Now.AddHours(-50) }, Now, alerts);

        var (category, _, body) = Assert.Single(alerts);
        Assert.Equal("data-stale", category);
        Assert.Contains("50", body);
    }

    // The gateway polls a sleeping car once a day, so a day of silence is normal.
    [Fact]
    public void CheckDataStale_ADayOfSilence_NoAlert()
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckDataStale(new TelemetrySnapshot { LastVehicleStateAt = Now.AddHours(-25) }, Now, alerts);

        Assert.Empty(alerts);
    }

    // A message replayed on reconnect is written now but carries the poll stamp it was sent with.
    [Fact]
    public void CheckDataStale_ReplayedOldPoll_StillCountsAsSilent()
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckDataStale(new TelemetrySnapshot { RecordedAt = Now, LastVehicleStateAt = Now.AddDays(-3) }, Now, alerts);

        Assert.Equal("data-stale", Assert.Single(alerts).Item1);
    }

    [Fact]
    public void CheckDataStale_ThresholdZero_NeverFires()
    {
        var svc = CreateService(alertThresholds: AlertThresholds.Default with { StaleDataHours = 0 });
        var alerts = new List<(string, string, string)>();

        svc.CheckDataStale(new TelemetrySnapshot { LastVehicleStateAt = Now.AddDays(-30) }, Now, alerts);

        Assert.Empty(alerts);
    }

    // ---------------------------------------------------------------------------
    // CheckAuxBatteryWhileParked: low on poll after poll, not one dip
    // ---------------------------------------------------------------------------

    private static TelemetrySnapshot Volts(double? voltage) => Locked(s => s.BatteryVoltage = voltage);

    [Fact]
    public void CheckAuxBatteryWhileParked_LowOnEveryPoll_FiresAlertWithTheNewestVoltage()
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckAuxBatteryWhileParked(Polls(Volts(11.9), Volts(11.8), Volts(11.8), Volts(11.7)), AlertThresholds.Default, alerts);

        var (category, _, body) = Assert.Single(alerts);
        Assert.Equal("low-12v", category);
        Assert.Contains(11.7.ToString("0.0", CultureInfo.CurrentUICulture), body);
    }

    [Fact]
    public void CheckAuxBatteryWhileParked_OneLowPoll_NoAlert()
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckAuxBatteryWhileParked(Polls(Volts(12.4), Volts(12.4), Volts(12.4), Volts(11.6)), AlertThresholds.Default, alerts);

        Assert.Empty(alerts);
    }

    [Fact]
    public void CheckAuxBatteryWhileParked_NoVoltageReported_NoAlert()
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckAuxBatteryWhileParked(Polls(Volts(null), Volts(null), Volts(null), Volts(null)), AlertThresholds.Default, alerts);

        Assert.Empty(alerts);
    }

    [Fact]
    public void CheckAuxBatteryWhileParked_UsesTheConfiguredVoltage()
    {
        var svc = CreateService();
        var alerts = new List<(string, string, string)>();

        svc.CheckAuxBatteryWhileParked(Polls(Volts(12.2), Volts(12.2), Volts(12.2), Volts(12.2)), AlertThresholds.Default with { AuxBatteryLowVolt = 12.3 }, alerts);

        Assert.Equal("low-12v", Assert.Single(alerts).Item1);
    }

    [Theory]
    [InlineData(11.6, 11.9, true)]
    [InlineData(11.7, 12.0, true)]
    [InlineData(11.7, 11.9, false)]
    [InlineData(11.9, 11.9, false)]
    [InlineData(12.1, 11.9, false)]
    [InlineData(11.0, null, false)]
    public void HasDroppedFurther_CountsADropOfAtLeastThreeTenths(double voltage, double? warnedAbout, bool expected)
    {
        Assert.Equal(expected, PushNotificationCheckService.HasDroppedFurther(voltage, warnedAbout));
    }

    // ---------------------------------------------------------------------------
    // CheckParkedAsync and the 12V battery: once per parking, again when it drops further
    // ---------------------------------------------------------------------------

    // A car that parked at parkedAt with its 12V battery at the given voltages, one poll each,
    // two and a half minutes apart.
    private static async Task<Vehicle> ParkedWithVoltagesAsync(
        AppDbContext db, DateTime parkedAt, CancellationToken ct, params (TimeSpan After, double Volts)[] polls)
    {
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001", LastParkedAt = parkedAt };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        db.TelemetrySnapshots.AddRange(polls.Select(p => new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = parkedAt + p.After,
            LastVehicleStateAt = parkedAt + p.After,
            IsLocked = true,
            EngineRunning = false,
            BatteryVoltage = p.Volts,
        }));
        await db.SaveChangesAsync(ct);
        return vehicle;
    }

    private static (TimeSpan, double)[] PollsFrom(TimeSpan start, double volts) =>
        [.. Enumerable.Range(0, 4).Select(i => (start + TimeSpan.FromSeconds(150 * i), volts))];

    private static void AddLow12VSentAt(AppDbContext db, Vehicle vehicle, DateTime at) =>
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Weak 12V battery",
            Category = NotificationCategories.Low12V,
            VehicleId = vehicle.Id,
            CreatedAt = at,
        });

    private static Task CheckParkedAsync(FakePushSender push, Vehicle vehicle, AppDbContext db, DateTime now, CancellationToken ct) =>
        CreateService(push: push).CheckParkedAsync(
            vehicle, Parked(), new TelemetryRepository(db), new VehicleRepository(db), new NotificationRepository(db), now, ct);

    [Fact]
    public async Task CheckParkedAsync_Low12V_SendsTheAlert()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = await ParkedWithVoltagesAsync(db, now.AddHours(-1), ct, PollsFrom(TimeSpan.Zero, 11.9));
        var push = new FakePushSender();

        await CheckParkedAsync(push, vehicle, db, now, ct);

        Assert.Equal(NotificationCategories.Low12V, Assert.Single(push.Sent).Category);
    }

    // The cold-weather case: woken now and then, the car is still as low as when it was warned
    // about hours ago. The cooldown has run out, but there is nothing new to report.
    [Fact]
    public async Task CheckParkedAsync_Low12VAlreadyWarnedThisParkingAndNoLower_SendsNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        var parkedAt = now.AddHours(-8);
        await using var db = CreateDb();
        var vehicle = await ParkedWithVoltagesAsync(
            db, parkedAt, ct, [.. PollsFrom(TimeSpan.Zero, 11.9), .. PollsFrom(TimeSpan.FromHours(7), 11.8)]);
        AddLow12VSentAt(db, vehicle, parkedAt.AddMinutes(15));
        await db.SaveChangesAsync(ct);
        var push = new FakePushSender();

        await CheckParkedAsync(push, vehicle, db, now, ct);

        Assert.Empty(push.Sent);
    }

    [Fact]
    public async Task CheckParkedAsync_Low12VDroppedFurtherSinceTheWarning_SendsAgain()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        var parkedAt = now.AddHours(-8);
        await using var db = CreateDb();
        var vehicle = await ParkedWithVoltagesAsync(
            db, parkedAt, ct, [.. PollsFrom(TimeSpan.Zero, 11.9), .. PollsFrom(TimeSpan.FromHours(7), 11.6)]);
        AddLow12VSentAt(db, vehicle, parkedAt.AddMinutes(15));
        await db.SaveChangesAsync(ct);
        var push = new FakePushSender();

        await CheckParkedAsync(push, vehicle, db, now, ct);

        Assert.Equal(NotificationCategories.Low12V, Assert.Single(push.Sent).Category);
    }

    // A warning from before the car last parked belongs to another parking: a drive in between
    // should have charged the battery, so still being low is news.
    [Fact]
    public async Task CheckParkedAsync_Low12VWarnedOnlyInAnEarlierParking_SendsTheAlert()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        var parkedAt = now.AddHours(-1);
        await using var db = CreateDb();
        var vehicle = await ParkedWithVoltagesAsync(db, parkedAt, ct, PollsFrom(TimeSpan.Zero, 11.9));
        AddLow12VSentAt(db, vehicle, parkedAt.AddHours(-5));
        await db.SaveChangesAsync(ct);
        var push = new FakePushSender();

        await CheckParkedAsync(push, vehicle, db, now, ct);

        Assert.Equal(NotificationCategories.Low12V, Assert.Single(push.Sent).Category);
    }

    // ---------------------------------------------------------------------------
    // CheckLevelsAsync: one alert per report, however long the car sleeps
    // ---------------------------------------------------------------------------

    private static async Task<Vehicle> AddVehicleAsync(AppDbContext db, CancellationToken ct)
    {
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        return vehicle;
    }

    private static TelemetrySnapshot SoftTyreReportedAt(DateTime polledAt) =>
        new() { RecordedAt = polledAt, LastVehicleStateAt = polledAt, TyrePressureFrontLeft = 1.9 };

    // The overnight case: the alert went out after the last poll, over an hour ago, and the car
    // has sent nothing since. The cooldown has run out, but there is nothing new to report.
    [Fact]
    public async Task CheckLevelsAsync_AlreadyAlertedOnTheLastReport_SendsNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = await AddVehicleAsync(db, ct);
        var polledAt = now.AddHours(-6);
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Low tyre",
            Category = NotificationCategories.LowTyre,
            VehicleId = vehicle.Id,
            CreatedAt = polledAt.AddMinutes(4),
        });
        await db.SaveChangesAsync(ct);
        var push = new FakePushSender();

        await CreateService(push: push).CheckLevelsAsync(vehicle, SoftTyreReportedAt(polledAt), new TelemetryRepository(db), new NotificationRepository(db), now, ct);

        Assert.Empty(push.Sent);
    }

    [Fact]
    public async Task CheckLevelsAsync_NewReportStillLow_SendsAgainOnceTheCooldownHasPassed()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = await AddVehicleAsync(db, ct);
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Low tyre",
            Category = NotificationCategories.LowTyre,
            VehicleId = vehicle.Id,
            CreatedAt = now.AddHours(-3),
        });
        await db.SaveChangesAsync(ct);
        var push = new FakePushSender();

        await CreateService(push: push).CheckLevelsAsync(vehicle, SoftTyreReportedAt(now.AddMinutes(-2)), new TelemetryRepository(db), new NotificationRepository(db), now, ct);

        Assert.Equal("low-tyre", Assert.Single(push.Sent).Category);
    }

    // ---------------------------------------------------------------------------
    // CheckLevelsAsync: a charge the gateway only assumes has stopped
    // ---------------------------------------------------------------------------

    // One poll of a plugged-in car: it is stored as the Worker stores it, then the levels are checked.
    private static async Task PollChargingAsync(
        AppDbContext db, PushNotificationCheckService svc, Vehicle vehicle, DateTime at, bool charging, DateTime chargeDataAt, double soc, CancellationToken ct)
    {
        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = at,
            LastVehicleStateAt = at,
            LastChargeStateAt = chargeDataAt == at ? at : null,
            IsCharging = charging,
        });
        await db.SaveChangesAsync(ct);
        var latest = new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = at,
            LastVehicleStateAt = at,
            LastChargeStateAt = chargeDataAt,
            IsCharging = charging,
            ChargerConnected = true,
            EvSocPercent = soc,
        };
        await svc.CheckLevelsAsync(vehicle, latest, new TelemetryRepository(db), new NotificationRepository(db), at, ct);
    }

    [Fact]
    public async Task CheckLevelsAsync_AssumedStop_IsReportedOnceTheCarConfirmsIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var t0 = DateTime.UtcNow.AddHours(-5);
        await using var db = CreateDb();
        var vehicle = await AddVehicleAsync(db, ct);
        vehicle.Settings = new VehicleSettings { VehicleType = "bev" };
        var push = new FakePushSender();
        var svc = CreateService(push: push);

        await PollChargingAsync(db, svc, vehicle, t0, charging: true, chargeDataAt: t0, soc: 54, ct);
        await PollChargingAsync(db, svc, vehicle, t0.AddMinutes(15), charging: false, chargeDataAt: t0, soc: 54, ct);
        Assert.Empty(push.Sent);

        var back = t0.AddHours(2);
        await PollChargingAsync(db, svc, vehicle, back, charging: false, chargeDataAt: back, soc: 80, ct);
        var sent = Assert.Single(push.Sent);
        Assert.Equal(NotificationCategories.ChargingComplete, sent.Category);
        Assert.Contains("80%", sent.Body);
    }

    [Fact]
    public async Task CheckLevelsAsync_AssumedStopOfAChargeStillRunning_SendsNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var t0 = DateTime.UtcNow.AddHours(-5);
        await using var db = CreateDb();
        var vehicle = await AddVehicleAsync(db, ct);
        vehicle.Settings = new VehicleSettings { VehicleType = "bev" };
        var push = new FakePushSender();
        var svc = CreateService(push: push);

        await PollChargingAsync(db, svc, vehicle, t0, charging: true, chargeDataAt: t0, soc: 54, ct);
        await PollChargingAsync(db, svc, vehicle, t0.AddMinutes(15), charging: false, chargeDataAt: t0, soc: 54, ct);
        var back = t0.AddMinutes(40);
        await PollChargingAsync(db, svc, vehicle, back, charging: true, chargeDataAt: back, soc: 61, ct);

        Assert.Empty(push.Sent);
    }

    // ---------------------------------------------------------------------------
    // Per-car settings: each car's own levels, the deployment's where it has none
    // ---------------------------------------------------------------------------

    private static TelemetrySnapshot ReportedNow(DateTime now, Action<TelemetrySnapshot> configure)
    {
        var s = new TelemetrySnapshot { RecordedAt = now.AddMinutes(-2), LastVehicleStateAt = now.AddMinutes(-2) };
        configure(s);
        return s;
    }

    // 2.3 bar is above the deployment's 2.2: a car with nothing of its own is not warned.
    [Fact]
    public async Task CheckLevelsAsync_CarWithoutSettings_KeepsTheDeploymentLevels()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = await AddVehicleAsync(db, ct);
        var push = new FakePushSender();

        await CreateService(push: push).CheckLevelsAsync(
            vehicle, ReportedNow(now, s => s.TyrePressureFrontLeft = 2.3), new TelemetryRepository(db), new NotificationRepository(db), now, ct);

        Assert.Empty(push.Sent);
    }

    [Fact]
    public async Task CheckLevelsAsync_CarWithItsOwnTyreLevel_IsWarnedBelowIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = await AddVehicleAsync(db, ct);
        vehicle.Settings = new VehicleSettings { TyreLowBar = 2.4, TyreGoodBar = 2.7 };
        var push = new FakePushSender();

        await CreateService(push: push).CheckLevelsAsync(
            vehicle, ReportedNow(now, s => s.TyrePressureFrontLeft = 2.3), new TelemetryRepository(db), new NotificationRepository(db), now, ct);

        Assert.Equal(NotificationCategories.LowTyre, Assert.Single(push.Sent).Category);
    }

    // The type set for the car counts as well: nothing detected would take it for one with a tank.
    [Fact]
    public async Task CheckLevelsAsync_CarSetToAHybridWithItsOwnFuelLevel_IsWarnedBelowIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = await AddVehicleAsync(db, ct);
        vehicle.Settings = new VehicleSettings { VehicleType = "hev", LowFuelPercent = 30 };
        var push = new FakePushSender();

        await CreateService(push: push).CheckLevelsAsync(
            vehicle, ReportedNow(now, s => s.FuelLevelPercent = 25), new TelemetryRepository(db), new NotificationRepository(db), now, ct);

        Assert.Equal(NotificationCategories.LowFuel, Assert.Single(push.Sent).Category);
    }

    // ---------------------------------------------------------------------------
    // Moved while parked: a report well away from the spot the car parked on
    // ---------------------------------------------------------------------------

    private static Vehicle ParkedInAmsterdam(DateTime? parkedAt = null) => new()
    {
        Vin = "FAKEVN00000000001",
        LastParkedAt = parkedAt ?? ParkedAt,
        ParkedLatitude = 52.3700,
        ParkedLongitude = 4.8900,
    };

    [Fact]
    public void CheckMovedWhileParked_TwoKilometresAway_Warns()
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckMovedWhileParked(
            ParkedInAmsterdam(), Parked(s => { s.Latitude = 52.3880; s.Longitude = 4.8900; }), alerts);

        var (category, _, body) = Assert.Single(alerts);
        Assert.Equal(NotificationCategories.MovedParked, category);
        Assert.Contains("km", body);
    }

    // A garage or a car park can put a parked car's fix a hundred metres off.
    [Fact]
    public void CheckMovedWhileParked_GpsWanderingNearby_StaysQuiet()
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckMovedWhileParked(
            ParkedInAmsterdam(), Parked(s => { s.Latitude = 52.3709; s.Longitude = 4.8905; }), alerts);

        Assert.Empty(alerts);
    }

    // A fix that strayed further still, as one from under a roof can: 0,7 km.
    [Fact]
    public void CheckMovedWhileParked_GpsStrayingUnderAKilometre_StaysQuiet()
    {
        var alerts = new List<(string, string, string)>();

        CreateService().CheckMovedWhileParked(
            ParkedInAmsterdam(), Parked(s => { s.Latitude = 52.3763; s.Longitude = 4.8900; }), alerts);

        Assert.Empty(alerts);
    }

    [Fact]
    public void CheckMovedWhileParked_NoParkedPositionOrNoFix_StaysQuiet()
    {
        var alerts = new List<(string, string, string)>();
        var far = Parked(s => { s.Latitude = 51.0; s.Longitude = 4.0; });

        CreateService().CheckMovedWhileParked(new Vehicle { Vin = "FAKEVN00000000001", LastParkedAt = ParkedAt }, far, alerts);
        CreateService().CheckMovedWhileParked(ParkedInAmsterdam(), Parked(), alerts);

        Assert.Empty(alerts);
    }

    // The car keeps reporting from its new spot; one warning per parking is enough.
    [Fact]
    public async Task CheckParkedAsync_MovedAndAlreadyWarnedThisParking_SendsNothingMore()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = ParkedInAmsterdam(now.AddHours(-3));
        db.Vehicles.Add(vehicle);
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Car moved while parked",
            Category = NotificationCategories.MovedParked,
            VehicleId = 1,
            CreatedAt = now.AddHours(-2),
        });
        await db.SaveChangesAsync(ct);
        var moved = Parked(s => { s.Latitude = 52.3880; s.Longitude = 4.8900; });
        var push = new FakePushSender();

        await CreateService(push: push).CheckParkedAsync(vehicle, moved, new TelemetryRepository(db), new VehicleRepository(db), new NotificationRepository(db), now, ct);

        Assert.Empty(push.Sent);
    }

    [Fact]
    public async Task CheckParkedAsync_Moved_SendsTheWarning()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = ParkedInAmsterdam(now.AddHours(-3));
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        var moved = Parked(s => { s.Latitude = 52.3880; s.Longitude = 4.8900; });
        var push = new FakePushSender();

        await CreateService(push: push).CheckParkedAsync(vehicle, moved, new TelemetryRepository(db), new VehicleRepository(db), new NotificationRepository(db), now, ct);

        Assert.Equal(NotificationCategories.MovedParked, Assert.Single(push.Sent).Category);
    }

    // ---------------------------------------------------------------------------
    // Unseen drive: moved, but the odometer counted it (issue #640)
    // ---------------------------------------------------------------------------

    private static async Task<Vehicle> ParkedInAmsterdamAtAsync(AppDbContext db, DateTime parkedAt, double? odometerKm, CancellationToken ct)
    {
        var vehicle = ParkedInAmsterdam(parkedAt);
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        if (odometerKm is not null)
        {
            db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = parkedAt.AddMinutes(1), OdometerKm = odometerKm });
            await db.SaveChangesAsync(ct);
        }

        return vehicle;
    }

    // A poll that reported the car's position, its speed and its odometer together.
    private static async Task<TelemetrySnapshot> SeenAsync(
        AppDbContext db, Vehicle vehicle, DateTime at, double lat, double lon, double odometerKm, CancellationToken ct, double speed = 0)
    {
        var poll = new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = at,
            Latitude = lat,
            Longitude = lon,
            Speed = speed,
            OdometerKm = odometerKm,
            EngineRunning = false,
        };
        db.TelemetrySnapshots.Add(poll);
        await db.SaveChangesAsync(ct);
        return poll;
    }

    // Amsterdam to Utrecht is 35 km in a straight line.
    private const double UtrechtLat = 52.0907, UtrechtLon = 5.1214;

    // The gateway slept through the drive: the first report after it is 35 km away, engine off, and
    // the odometer counted 45 km.
    [Fact]
    public async Task CheckParkedAsync_MovedAndTheOdometerCountedIt_ParksTheCarThereWithoutAWarning()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = await ParkedInAmsterdamAtAsync(db, now.AddHours(-5), 24000, ct);
        var seenAt = now.AddMinutes(-3);
        var utrecht = await SeenAsync(db, vehicle, seenAt, UtrechtLat, UtrechtLon, 24045, ct);
        var push = new FakePushSender();

        await CreateService(push: push).CheckParkedAsync(vehicle, utrecht, new TelemetryRepository(db), new VehicleRepository(db), new NotificationRepository(db), now, ct);

        Assert.Empty(push.Sent);
        var parked = await db.Vehicles.AsNoTracking().SingleAsync(ct);
        Assert.Equal((seenAt, UtrechtLat, UtrechtLon), (parked.LastParkedAt, parked.ParkedLatitude, parked.ParkedLongitude));
    }

    // A tow truck or a ferry moves the car without adding to its odometer.
    [Fact]
    public async Task CheckParkedAsync_MovedWithTheOdometerStill_WarnsAndKeepsTheSpot()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var parkedAt = now.AddHours(-3);
        var vehicle = await ParkedInAmsterdamAtAsync(db, parkedAt, 24000, ct);
        var moved = await SeenAsync(db, vehicle, now.AddMinutes(-1), 52.3880, 4.8900, 24000.4, ct);
        var push = new FakePushSender();

        await CreateService(push: push).CheckParkedAsync(vehicle, moved, new TelemetryRepository(db), new VehicleRepository(db), new NotificationRepository(db), now, ct);

        Assert.Equal(NotificationCategories.MovedParked, Assert.Single(push.Sent).Category);
        var parked = await db.Vehicles.AsNoTracking().SingleAsync(ct);
        Assert.Equal((parkedAt, 52.3700), (parked.LastParkedAt, parked.ParkedLatitude));
    }

    // Towed to Utrecht, then driven a kilometre off the truck: far too little for 35 km.
    [Fact]
    public async Task CheckParkedAsync_TowedFarAndDrivenALittle_StillWarns()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = await ParkedInAmsterdamAtAsync(db, now.AddHours(-5), 24000, ct);
        var utrecht = await SeenAsync(db, vehicle, now.AddMinutes(-3), UtrechtLat, UtrechtLon, 24001, ct);
        var push = new FakePushSender();

        await CreateService(push: push).CheckParkedAsync(vehicle, utrecht, new TelemetryRepository(db), new VehicleRepository(db), new NotificationRepository(db), now, ct);

        Assert.Equal(NotificationCategories.MovedParked, Assert.Single(push.Sent).Category);
    }

    // The engine reading can be stale; a fix that reports the car moving is no parking.
    [Fact]
    public async Task ParkAfterUnseenDriveAsync_NewestFixMoving_LeavesTheSpot()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = await ParkedInAmsterdamAtAsync(db, now.AddHours(-5), 24000, ct);
        await SeenAsync(db, vehicle, now.AddMinutes(-1), UtrechtLat, UtrechtLon, 24045, ct, speed: 70);

        Assert.False(await CreateService().ParkAfterUnseenDriveAsync(vehicle, new TelemetryRepository(db), new VehicleRepository(db), now, ct));
        Assert.Equal(52.3700, vehicle.ParkedLatitude);
    }

    // Under the margin a fix from a garage can stray, with the final kilometre landing late.
    [Fact]
    public async Task ParkAfterUnseenDriveAsync_UnderTheDriftMargin_LeavesTheSpot()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = await ParkedInAmsterdamAtAsync(db, now.AddHours(-3), 24000, ct);
        await SeenAsync(db, vehicle, now.AddMinutes(-1), 52.3790, 4.8900, 24001, ct);

        Assert.False(await CreateService().ParkAfterUnseenDriveAsync(vehicle, new TelemetryRepository(db), new VehicleRepository(db), now, ct));
        Assert.Equal(52.3700, vehicle.ParkedLatitude);
    }

    [Fact]
    public async Task ParkAfterUnseenDriveAsync_NoOdometerReadingAtParking_LeavesTheSpot()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        await using var db = CreateDb();
        var vehicle = await ParkedInAmsterdamAtAsync(db, now.AddHours(-3), odometerKm: null, ct);
        await SeenAsync(db, vehicle, now.AddMinutes(-1), UtrechtLat, UtrechtLon, 24045, ct);

        Assert.False(await CreateService().ParkAfterUnseenDriveAsync(vehicle, new TelemetryRepository(db), new VehicleRepository(db), now, ct));
        Assert.Equal(52.3700, vehicle.ParkedLatitude);
    }
}
