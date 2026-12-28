using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class ChargeSessionHistoryTests
{
    private static readonly DateTime T0 = new(2026, 3, 1, 18, 0, 0, DateTimeKind.Utc);

    private static ChargeSessionReading Reading(
        int minute,
        bool? charging = null,
        double? soc = null,
        DateTime? chargeStateAt = null,
        double? single = null,
        double? three = null,
        double? hv = null,
        string? type = null) =>
        new(minute, T0.AddMinutes(minute), chargeStateAt, charging, soc, type, null, null,
            null, null, null, null, hv, single, three);

    // ── ChargerPower: the gateway's figures are kW, and only one phase figure is right ──

    [Theory]
    // Issue #570: a single-phase charger, the battery taking 4.0 kW.
    [InlineData(4.3427, 2.5071, -4.0, 4.3427)]
    // A three-phase charger, where the single-phase figure reads 1.7 times the truth.
    [InlineData(19.05, 11.0, -10.4, 11.0)]
    // Without the battery's power there is nothing to choose by: the three-phase figure, as before.
    [InlineData(4.3, 2.5, null, 2.5)]
    [InlineData(4.3, 2.5, 0.0, 2.5)]
    [InlineData(3.68, null, -3.4, 3.68)]
    [InlineData(null, 11.0, -10.4, 11.0)]
    // DC bypasses the onboard charger, which reads zero: the battery's power is the charge.
    [InlineData(0.0, 0.0, -74.5, 74.5)]
    [InlineData(null, null, -50.0, 50.0)]
    public void ChargerPower_PicksTheFigureClosestToTheBattery(double? single, double? three, double? hv, double expected) =>
        Assert.Equal(expected, ChargerPower.Kw(single, three, hv));

    // Rows written before #574 hold the onboard charger's figures in watts, as the gateway sends them.
    [Theory]
    [InlineData(4342.7, 2507.1, -4.0, 4.3427)]
    [InlineData(null, 11000.0, -10.4, 11.0)]
    [InlineData(7200.0, null, null, 7.2)]
    // The wrong phase figure on a 22 kW charger is still kW, not watts.
    [InlineData(37.4, 22.0, -21.0, 22.0)]
    public void ChargerPower_ReadsOldRowsInWatts(double? single, double? three, double? hv, double expected) =>
        Assert.Equal(expected, ChargerPower.Kw(single, three, hv)!.Value, 6);

    [Fact]
    public void ChargerPower_IsNullWithoutAnyFigure()
    {
        Assert.Null(ChargerPower.Kw(null, null, null));
        Assert.Null(ChargerPower.Kw(0, 0, 0));
        Assert.Null(ChargerPower.Kw(double.NaN, null, null));
    }

    [Theory]
    [InlineData("bev", true)]
    [InlineData("phev", true)]
    [InlineData("unknown", true)]
    [InlineData("hev", false)]
    public void Applies_ToEveryCarButAPlainHybrid(string vehicleType, bool expected) =>
        Assert.Equal(expected, ChargeSessionHistory.Applies(vehicleType));

    // ── Build ──

    [Fact]
    public void Build_TakesPowerInKilowatts()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            Reading(0, charging: true, soc: 40, single: 7.1),
            Reading(10, single: 7.4),
            Reading(20, charging: false, soc: 50),
        ]);

        Assert.Equal(7.4, Assert.Single(sessions).MaxPowerKw);
    }

    [Fact]
    public void Build_IgnoresAReplayOfAnOlderPoll()
    {
        // The gateway restarts after a charge ended and publishes its retained topics again,
        // charging=true among them, stamped with the poll they came from.
        var sessions = ChargeSessionHistory.Build(
        [
            Reading(0, charging: true, soc: 40, chargeStateAt: T0),
            Reading(60, charging: false, soc: 80, chargeStateAt: T0.AddMinutes(60)),
            Reading(120, charging: true, soc: 40, chargeStateAt: T0),
            Reading(125, charging: false, soc: 80, chargeStateAt: T0.AddMinutes(125)),
        ]);

        var session = Assert.Single(sessions);
        Assert.Equal(T0, session.StartedAt);
        Assert.Equal(T0.AddMinutes(60), session.EndedAt);
    }

    [Fact]
    public void Build_KeepsARowWithoutAStamp()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            Reading(0, charging: true, soc: 40, chargeStateAt: T0),
            Reading(30, charging: false, soc: 60),
        ]);

        Assert.Equal(T0.AddMinutes(30), Assert.Single(sessions).EndedAt);
    }

    // Discussion 527: a Marvel R on the plug ran its climate each morning. The car said it was
    // charging and ended a little lower; that stretch is no charge.
    [Fact]
    public void Build_LeavesOutAStretchTheBatteryGainedNothingIn()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            Reading(0, charging: true, soc: 50),
            Reading(300, charging: false, soc: 80),
            Reading(600, charging: true, soc: 80),
            Reading(615, soc: 79.7),
            Reading(630, charging: false, soc: 79.3),
        ]);

        var session = Assert.Single(sessions);
        Assert.Equal(50, session.StartSocPercent);
    }

    [Theory]
    // A topped-up battery: the percentage stays put but the energy in it rose.
    [InlineData(80.0, 80.0, 0.4, false)]
    [InlineData(80.0, 79.3, -0.5, true)]
    [InlineData(80.0, 80.0, null, true)]
    [InlineData(40.0, 60.0, null, false)]
    // Without a state of charge there is nothing to tell by: kept, as before.
    [InlineData(null, null, null, false)]
    public void GainedNothing_GoesByTheStateOfChargeAndTheEnergyInTheBattery(
        double? startSoc, double? endSoc, double? gainedKwh, bool expected) =>
        Assert.Equal(expected, ChargeSessionHistory.GainedNothing(new ChargeSession(
            T0, T0.AddMinutes(30), startSoc, endSoc, "AC", null, null, null, null, null, gainedKwh, null)));

    [Fact]
    public void Build_KeepsASessionStillRunning_ThatHasNotGainedYet()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            Reading(0, charging: true, soc: 60),
            Reading(5, soc: 60),
        ]);

        Assert.Null(Assert.Single(sessions).EndedAt);
    }

    // ── A stop the gateway only assumes, after polls without charge data ──

    // One poll: the stamp on the vehicle status always, the one on the charge data only when it came.
    private static ChargeSessionReading Poll(
        int minute, bool? charging, double? soc = null, bool chargeData = true,
        int? startMinute = null, int? endMinute = null, double odometer = 1000)
    {
        var at = T0.AddMinutes(minute);
        return new(minute, at, chargeData ? at.AddSeconds(3) : null, charging, soc, null,
            startMinute is { } s ? T0.AddMinutes(s) : null, endMinute is { } e ? T0.AddMinutes(e) : null,
            odometer, null, null, null, null, null, null, at);
    }

    private static ChargeSessionReading AssumedStop(int minute) => Poll(minute, charging: false, chargeData: false);

    [Fact]
    public void Build_AssumedStop_OfAChargeThatWentOn_DoesNotSplitIt()
    {
        var session = Assert.Single(ChargeSessionHistory.Build(
        [
            Poll(0, charging: true, soc: 40),
            AssumedStop(30),
            Poll(60, charging: true, soc: 55),
            Poll(120, charging: false, soc: 80, endMinute: 118),
        ]));

        Assert.Equal((T0, T0.AddMinutes(118)), (session.StartedAt, session.EndedAt));
        Assert.Equal((40, 80), (session.StartSocPercent, session.EndSocPercent));
    }

    [Fact]
    public void Build_AssumedStop_EndsWhenTheCarSaysTheChargeDid()
    {
        var session = Assert.Single(ChargeSessionHistory.Build(
        [
            Poll(0, charging: true, soc: 40),
            AssumedStop(30),
            Poll(600, charging: false, soc: 80, endMinute: 150),
        ]));

        Assert.Equal(T0.AddMinutes(150), session.EndedAt);
        Assert.Equal(80, session.EndSocPercent);
    }

    [Fact]
    public void Build_AssumedStop_WithNoChargeDataAfterIt_IsTheEnd()
    {
        var session = Assert.Single(ChargeSessionHistory.Build(
        [
            Poll(0, charging: true, soc: 40),
            Poll(15, charging: true, soc: 48),
            AssumedStop(60),
            Poll(200, charging: null, chargeData: false),
        ]));

        Assert.Equal(T0.AddMinutes(60), session.EndedAt);
        Assert.Equal(48, session.EndSocPercent);
    }

    // The level it left with counts, not what was left of it when the charge data came back.
    [Fact]
    public void Build_AssumedStop_ThenDriven_KeepsTheLevelItLeftWith()
    {
        var session = Assert.Single(ChargeSessionHistory.Build(
        [
            Poll(0, charging: true, soc: 40),
            AssumedStop(30),
            Poll(600, charging: null, soc: 80, chargeData: false),
            Poll(660, charging: false, soc: 62, endMinute: 150, odometer: 1070),
        ]));

        Assert.Equal(T0.AddMinutes(150), session.EndedAt);
        Assert.Equal(80, session.EndSocPercent);
        Assert.Equal(1000, session.OdometerKm);
    }

    // Upstream issue 519: the next charge, somewhere else, is the first the charge data tells of.
    [Fact]
    public void Build_AssumedStop_ThenChargingElsewhere_AreTwoCharges()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            Poll(0, charging: true, soc: 40),
            Poll(15, charging: true, soc: 48),
            AssumedStop(60),
            Poll(660, charging: true, soc: 35, startMinute: 650, odometer: 1070),
            Poll(720, charging: false, soc: 70, startMinute: 650, endMinute: 715, odometer: 1070),
        ]);

        Assert.Equal(2, sessions.Count);
        Assert.Equal((T0.AddMinutes(650), T0.AddMinutes(715), 70), (sessions[0].StartedAt, sessions[0].EndedAt, sessions[0].EndSocPercent));
        Assert.Equal((T0, T0.AddMinutes(60), 48), (sessions[1].StartedAt, sessions[1].EndedAt, sessions[1].EndSocPercent));
    }

    [Fact]
    public void Build_AssumedStop_ThenAnotherChargeWithoutDriving_AreTwoCharges()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            Poll(0, charging: true, soc: 40),
            Poll(15, charging: true, soc: 48),
            AssumedStop(60),
            Poll(300, charging: true, soc: 50, startMinute: 290),
            Poll(400, charging: false, soc: 80, startMinute: 290, endMinute: 395),
        ]);

        Assert.Equal([T0.AddMinutes(290), T0], sessions.Select(s => s.StartedAt));
        Assert.Equal(T0.AddMinutes(60), sessions[1].EndedAt);
    }

    // The Worker can cut one poll in two rows: the stop in the first, its charge stamp in the second.
    [Fact]
    public void Build_StopWhoseChargeStampIsInTheNextRow_IsTheCarsWord()
    {
        var stamp = Poll(30, charging: null, soc: 60) with { Id = 31, RecordedAt = T0.AddMinutes(30).AddSeconds(2) };
        var sessions = ChargeSessionHistory.Build(
        [
            Poll(0, charging: true, soc: 40),
            Poll(30, charging: false, soc: 60, chargeData: false),
            stamp,
            Poll(50, charging: true, soc: 60),
            Poll(90, charging: false, soc: 80),
        ]);

        Assert.Equal(2, sessions.Count);
        Assert.Equal(T0.AddMinutes(30), sessions[1].EndedAt);
    }

    // ── Charges no reading caught (#685, #570) ──

    // A reading as the HS in #570 sent them: the battery level and the car's own last charge times.
    private static ChargeSessionReading Reported(
        int minute, double? soc, int? startMinute, int? endMinute, bool? charging = false,
        double? kwh = null, double? odometer = null) =>
        new(minute, T0.AddMinutes(minute), null, charging, soc, null,
            startMinute is { } s ? T0.AddMinutes(s) : null, endMinute is { } e ? T0.AddMinutes(e) : null,
            odometer, null, null, kwh, null, null, null);

    // 28/11: parked at 17.6 % in the evening, charged on a timer from 23:10 to 02:38 while asleep,
    // and seen again next day at 99.6 %. No reading said "charging".
    [Fact]
    public void Build_RebuildsAChargeNoReadingCaught_FromTheCarsOwnTimes()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            Reported(0, soc: 17.6, startMinute: -3000, endMinute: -2900, odometer: 1200),
            Reported(18 * 60, soc: 99.6, startMinute: 255, endMinute: 463),
        ]);

        var session = Assert.Single(sessions);
        Assert.Equal(T0.AddMinutes(255), session.StartedAt);
        Assert.Equal(T0.AddMinutes(463), session.EndedAt);
        Assert.Equal(17.6, session.StartSocPercent);
        Assert.Equal(99.6, session.EndSocPercent);
        Assert.Equal(1200, session.OdometerKm);
        Assert.Null(session.ChargingType);
        Assert.True(session.IsUnseen);
    }

    // 25/11: the car topped up at 100 % and woke at 99.8 %: nothing gained, nothing shown.
    [Fact]
    public void Build_LeavesOutAReportedChargeTheBatteryGainedNothingFrom()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            Reported(0, soc: 100, startMinute: null, endMinute: null),
            Reported(36 * 60, soc: 99.8, startMinute: 22 * 60, endMinute: 23 * 60 + 25),
        ]);

        Assert.Empty(sessions);
    }

    // A charge the readings saw is not counted a second time from the times it reports.
    [Fact]
    public void Build_DoesNotRebuildAChargeTheReadingsSaw()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            Reported(0, soc: 40, startMinute: null, endMinute: null),
            Reported(30, soc: 45, startMinute: 20, endMinute: null, charging: true),
            Reported(120, soc: 80, startMinute: 20, endMinute: 110),
        ]);

        var session = Assert.Single(sessions);
        Assert.Equal(T0.AddMinutes(20), session.StartedAt);
        Assert.False(session.IsUnseen);
    }

    // Too far from any reading to say where the battery stood: left out rather than guessed.
    [Fact]
    public void Build_LeavesOutAReportedChargeWithoutReadingsCloseBy()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            Reported(0, soc: 20, startMinute: null, endMinute: null),
            Reported(5 * 24 * 60, soc: 90, startMinute: 4 * 24 * 60, endMinute: 4 * 24 * 60 + 200),
        ]);

        Assert.Empty(sessions);
    }

    [Fact]
    public void Build_RebuildsAChargeByTheEnergyInTheBattery_WithoutAPercentage()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            Reported(0, soc: null, startMinute: null, endMinute: null, kwh: 10.2),
            Reported(600, soc: null, startMinute: 200, endMinute: 400, kwh: 21.9),
        ]);

        Assert.Equal(11.7, Assert.Single(sessions).BatteryEnergyGainedKwh!.Value, 3);
    }

    // 24/11: plugged in at 78.8 % in the evening, charging from 23:10 on a timer, first seen
    // charging at 00:10 at 95.5 %. The session starts at the car's time and at 78.8 %.
    [Fact]
    public void Build_AChargeFirstSeenPartWay_StartsAtTheLevelBeforeItsReportedStart()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            Reported(0, soc: 78.8, startMinute: null, endMinute: null, kwh: 57.1),
            Reported(320, soc: 95.5, startMinute: 260, endMinute: null, charging: true, kwh: 69.2),
            Reported(350, soc: 100, startMinute: 260, endMinute: 341, kwh: 72.5),
        ]);

        var session = Assert.Single(sessions);
        Assert.Equal(T0.AddMinutes(260), session.StartedAt);
        Assert.Equal(78.8, session.StartSocPercent);
        Assert.Equal(15.4, session.BatteryEnergyGainedKwh!.Value, 3);
    }

    [Fact]
    public void Build_KeepsOnlySessionsThatOverlapThePeriod()
    {
        List<ChargeSessionReading> readings =
        [
            Reading(0, charging: true, soc: 40),
            Reading(60, charging: false, soc: 60),
            Reading(24 * 60, charging: true, soc: 30),
            Reading(25 * 60, charging: false, soc: 70),
        ];

        // A period that starts while the first session runs keeps it.
        Assert.Equal(2, ChargeSessionHistory.Build(readings, T0.AddMinutes(30), T0.AddDays(2)).Count);
        Assert.Equal(T0.AddDays(1), Assert.Single(ChargeSessionHistory.Build(readings, T0.AddHours(2), T0.AddDays(2))).StartedAt);
        Assert.Empty(ChargeSessionHistory.Build(readings, T0.AddHours(2), T0.AddHours(3)));
    }

    [Fact]
    public void PowerCurve_LeavesOutReadingsWithoutPower()
    {
        var curve = ChargeSessionHistory.PowerCurve(
        [
            Reading(10, single: 7.0, hv: -6.3),
            Reading(0, charging: true, single: 3.0),
            Reading(5, soc: 41),
        ]);

        Assert.Equal([T0, T0.AddMinutes(10)], curve.Select(point => point.RecordedAt));
        Assert.Equal([3.0, 7.0], curve.Select(point => point.PowerKw));
    }

    // ── ChargingKind: the gateway's raw drivetrain/chargingType ──

    [Theory]
    [InlineData("6", "AC")]
    [InlineData("7", "DC")]
    [InlineData("AC", "AC")]
    [InlineData("dc", "DC")]
    [InlineData("10", null)]
    [InlineData("3", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ChargingKind_MapsTheGatewaysNumbers(string? value, string? expected) =>
        Assert.Equal(expected, ChargingKind.FromGateway(value));

    [Fact]
    public void Build_TakesTheKindFromTheSessionsOwnReadings()
    {
        var sessions = ChargeSessionHistory.Build(
        [
            // A DC charge, then "charging ended" (10) before the car is plugged in again.
            Reading(0, charging: true, soc: 30, type: "7"),
            Reading(30, charging: false, soc: 70, type: "10"),
            // The next charge starts before its first reading carries a kind.
            Reading(24 * 60, charging: true, soc: 40),
            Reading(24 * 60 + 5, soc: 41, type: "6"),
            Reading(25 * 60, charging: false, soc: 60, type: "10"),
        ]);

        Assert.Equal(["AC", "DC"], sessions.Select(s => s.ChargingType));
    }
}
