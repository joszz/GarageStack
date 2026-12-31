using GarageStack.Core.Models;
using GarageStack.Data.Demo;

namespace GarageStack.Tests;

/// <summary>
/// What the Demo Controls change on a demo car, and how the car's state stays in one piece: a
/// charge needs the cable and shows a power, driving unplugs the car, parking stops it.
/// </summary>
public class DemoStatusOverrideTests
{
    private static readonly int Zs = DemoVehicleRepository.DemoVehicle.Id;
    private static readonly int Hs = DemoVehicleRepository.SecondDemoVehicle.Id;

    // A demo car's own level follows its history, which depends on the date, and a full battery does
    // not charge: a test that starts a charge sets a level below the target first.
    private const double RoomToCharge = 50;

    private static readonly DemoStatusOverrideDto Nothing = new(
        null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);

    private static async Task<TelemetrySnapshot> AfterAsync(DemoTelemetryRepository telemetry, int vehicleId, DemoStatusOverrideDto change)
    {
        telemetry.ApplyOverride(vehicleId, change);
        return (await telemetry.GetMergedLatestAsync(vehicleId, TestContext.Current.CancellationToken))!;
    }

    [Fact]
    public async Task TheSunroof_OpensAndShuts_AndStaysAsItIsWhenLeftOut()
    {
        var telemetry = new DemoTelemetryRepository();

        Assert.False((await AfterAsync(telemetry, Hs, Nothing)).SunRoofOpen);
        Assert.True((await AfterAsync(telemetry, Hs, Nothing with { SunRoofOpen = true })).SunRoofOpen);
        Assert.True((await AfterAsync(telemetry, Hs, Nothing)).SunRoofOpen);
        Assert.False((await AfterAsync(telemetry, Hs, Nothing with { SunRoofOpen = false })).SunRoofOpen);
    }

    [Fact]
    public async Task AnUnmeasuredOutsideTemperature_LastsUntilTheNextReading()
    {
        var telemetry = new DemoTelemetryRepository();

        var without = await AfterAsync(telemetry, Zs, Nothing with { ExteriorTemperatureUnmeasured = true });
        Assert.Equal((null, true), (without.ExteriorTemperature, without.ExteriorTemperatureUnmeasured));
        Assert.True((await AfterAsync(telemetry, Zs, Nothing)).ExteriorTemperatureUnmeasured);

        var again = await AfterAsync(telemetry, Zs, Nothing with { ExteriorTemperature = 0 });
        Assert.Equal((0.0, false), (again.ExteriorTemperature, again.ExteriorTemperatureUnmeasured));
    }

    // The dashboard's card goes by the voltage the battery has held.
    [Fact]
    public async Task The12VBattery_HoldsTheVoltageItIsSetTo()
    {
        var telemetry = new DemoTelemetryRepository();

        var low = await AfterAsync(telemetry, Zs, Nothing with { BatteryVoltage = 11.8 });

        Assert.Equal((11.8, 11.8), (low.BatteryVoltage, low.BatteryVoltageSustained));
    }

    [Fact]
    public async Task StartingACharge_PlugsTheCableIn_AndShowsWhatTheWallBoxGives()
    {
        var telemetry = new DemoTelemetryRepository();

        var zs = await AfterAsync(telemetry, Zs, Nothing with { EvSocPercent = RoomToCharge, IsCharging = true });

        Assert.Equal((true, true, "CHARGING_1"), (zs.IsCharging, zs.ChargerConnected, zs.BmsChargeStatus));
        Assert.Equal(6.8, zs.ObcPowerSinglePhase);
        Assert.Equal(-6.1, zs.HvPower);
    }

    [Fact]
    public async Task AChargeShowsTheTimeLeftToTheChargeTarget_AndNoChargeShowsNone()
    {
        var telemetry = new DemoTelemetryRepository();

        var parked = await AfterAsync(telemetry, Zs, Nothing with { EvSocPercent = 40 });
        Assert.Null(parked.RemainingChargingTime);

        // 40 to the 80 % target of a 70 kWh pack, at the 6.8 kW of the home charger.
        var slow = await AfterAsync(telemetry, Zs, Nothing with { IsCharging = true });
        Assert.Equal(247, slow.RemainingChargingTime);

        var fast = await AfterAsync(telemetry, Zs, Nothing with { ChargingType = "dc" });
        Assert.Equal(22, fast.RemainingChargingTime);

        var full = await AfterAsync(telemetry, Zs, Nothing with { EvSocPercent = 95 });
        Assert.Null(full.RemainingChargingTime);

        var stopped = await AfterAsync(telemetry, Zs, Nothing with { EvSocPercent = 40, IsCharging = false });
        Assert.Null(stopped.RemainingChargingTime);
    }

    [Fact]
    public async Task AChargeStopsByItselfAtTheChargeTarget_WithTheCableStillIn()
    {
        var telemetry = new DemoTelemetryRepository();
        await AfterAsync(telemetry, Zs, Nothing with { EvSocPercent = 65, IsCharging = true });

        var done = await AfterAsync(telemetry, Zs, Nothing with { EvSocPercent = 80 });

        Assert.Equal((false, true, "CHARGE_DONE"), (done.IsCharging, done.ChargerConnected, done.BmsChargeStatus));
        Assert.Equal(0, done.ObcPowerSinglePhase);
        Assert.Null(done.RemainingChargingTime);
    }

    [Fact]
    public async Task LoweringTheChargeTargetBelowTheLevel_EndsTheCharge()
    {
        var telemetry = new DemoTelemetryRepository();
        await AfterAsync(telemetry, Zs, Nothing with { EvSocPercent = 65, IsCharging = true });

        telemetry.ApplyCommand(Zs, "charge-target", "60");
        var done = (await telemetry.GetMergedLatestAsync(Zs, TestContext.Current.CancellationToken))!;

        Assert.Equal((false, true, 60), (done.IsCharging, done.ChargerConnected, done.SocTargetPercent));
    }

    [Fact]
    public async Task AFastCharge_ShowsItsPowerAtTheBattery_AndThePowerSentWins()
    {
        var telemetry = new DemoTelemetryRepository();

        var fast = await AfterAsync(telemetry, Zs, Nothing with { EvSocPercent = RoomToCharge, IsCharging = true, ChargingType = "dc" });
        Assert.Equal(("DC", -75.0, 0.0), (fast.ChargingType, fast.HvPower, fast.ObcPowerSinglePhase));

        var slower = await AfterAsync(telemetry, Zs, Nothing with { ChargingPowerKw = 50 });
        Assert.Equal(-50, slower.HvPower);
    }

    [Fact]
    public async Task PullingTheCable_EndsTheCharge_AndItsPower()
    {
        var telemetry = new DemoTelemetryRepository();
        await AfterAsync(telemetry, Hs, Nothing with { EvSocPercent = RoomToCharge, IsCharging = true });

        var hs = await AfterAsync(telemetry, Hs, Nothing with { ChargerConnected = false });

        Assert.Equal((false, false, "UNPLUGGED"), (hs.IsCharging, hs.ChargerConnected, hs.BmsChargeStatus));
        Assert.Equal((0.0, 0.0), (hs.ObcPowerSinglePhase, hs.HvPower));
    }

    [Fact]
    public async Task Driving_UnplugsAndMovesTheParkedCar_AndParkingStopsTheDrivingOne()
    {
        var telemetry = new DemoTelemetryRepository();

        var hs = await AfterAsync(telemetry, Hs, Nothing with { Driving = true });
        Assert.Equal((true, false, 50.0), (hs.EngineRunning, hs.ChargerConnected, hs.Speed));
        // The HS has no trip in progress, so none is counted: the trip log keeps its last trip as finished.
        Assert.Equal(0, hs.CurrentJourneyDistance);

        var zs = await AfterAsync(telemetry, Zs, Nothing with { Driving = false });
        Assert.Equal((false, 0.0, 0.0), (zs.EngineRunning, zs.Speed, zs.CurrentJourneyDistance));

        var again = await AfterAsync(telemetry, Zs, Nothing with { Driving = true, Speed = 120 });
        Assert.Equal(120, again.Speed);
        Assert.True(again.CurrentJourneyDistance > 0);
    }

    [Fact]
    public async Task DrivingOn_MovesTheCarAlongTheRoadAhead_AndZeroPutsItBack()
    {
        var telemetry = new DemoTelemetryRepository();
        var start = await AfterAsync(telemetry, Zs, Nothing);

        var on = await AfterAsync(telemetry, Zs, Nothing with { DrivenOnKm = 0.5 });
        Assert.NotEqual((start.Latitude, start.Longitude), (on.Latitude, on.Longitude));
        Assert.Equal(start.OdometerKm!.Value + 0.5, on.OdometerKm!.Value, 1);
        Assert.Equal(start.CurrentJourneyDistance!.Value + 0.5, on.CurrentJourneyDistance!.Value, 0.11);
        // The road's own speed there, and one sent with it wins.
        Assert.InRange(on.Speed!.Value, 50, 60);
        Assert.Equal(90, (await AfterAsync(telemetry, Zs, Nothing with { DrivenOnKm = 0.6, Speed = 90 })).Speed);

        var back = await AfterAsync(telemetry, Zs, Nothing with { DrivenOnKm = 0 });
        Assert.Equal(
            (start.Latitude, start.Longitude, start.Heading, start.Speed, start.OdometerKm, start.CurrentJourneyDistance),
            (back.Latitude, back.Longitude, back.Heading, back.Speed, back.OdometerKm, back.CurrentJourneyDistance));
    }

    [Fact]
    public async Task DrivingOn_LeavesAParkedCarWhereItStands()
    {
        var telemetry = new DemoTelemetryRepository();
        var parked = await AfterAsync(telemetry, Zs, Nothing with { Driving = false });

        var after = await AfterAsync(telemetry, Zs, Nothing with { DrivenOnKm = 0.5 });

        Assert.Equal((parked.Latitude, parked.Longitude, 0.0), (after.Latitude, after.Longitude, after.Speed));
    }

    [Fact]
    public async Task FuelTyresAndThe12VoltBattery_TakeWhatIsSent_AndTheFuelRangeFollows()
    {
        var telemetry = new DemoTelemetryRepository();

        var hs = await AfterAsync(telemetry, Hs, Nothing with
        {
            FuelLevelPercent = 50,
            TyrePressureFrontLeft = 1.8,
            TyrePressureRearRight = 3.1,
            BatteryVoltage = 11.6,
        });

        Assert.Equal(50, hs.FuelLevelPercent);
        Assert.Equal(272, hs.FuelRangeKm);
        Assert.Equal((1.8, 3.1, 11.6), (hs.TyrePressureFrontLeft, hs.TyrePressureRearRight, hs.BatteryVoltage));
    }

    // The charging rules only run when a change is about charging: closing a door leaves the cable
    // lock as a command set it.
    [Fact]
    public async Task AChangeThatIsNotAboutCharging_LeavesTheChargeAsItWas()
    {
        var telemetry = new DemoTelemetryRepository();
        Assert.Null(telemetry.ApplyCommand(Hs, "charging-cable-lock", "false"));

        var hs = await AfterAsync(telemetry, Hs, Nothing with { DriverDoorOpen = true });

        Assert.Equal((false, true), (hs.ChargingCableLock, hs.ChargerConnected));
    }

    [Fact]
    public async Task TheChargingCommand_ShowsThePowerOfTheCarsOwnWallBox()
    {
        var ct = TestContext.Current.CancellationToken;
        var telemetry = new DemoTelemetryRepository();
        await AfterAsync(telemetry, Hs, Nothing with { EvSocPercent = RoomToCharge });

        Assert.Null(telemetry.ApplyCommand(Hs, "charging", "true"));

        Assert.Equal(3.6, (await telemetry.GetMergedLatestAsync(Hs, ct))!.ObcPowerSinglePhase);
    }
}
