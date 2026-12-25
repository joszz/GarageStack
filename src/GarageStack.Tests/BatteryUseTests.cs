using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace GarageStack.Tests;

/// <summary>What a car that sends no day or since-charge counters gets from its odometer and battery.</summary>
public class BatteryUseTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 8, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 8);

    private static DateTime At(int hour, int minute = 0, int day = 8) => new(2026, 11, day, hour, minute, 0, DateTimeKind.Utc);

    private static (double Percent, bool Unseen) Total(params (double? Km, double? Soc, bool? Charging)[] readings)
    {
        var use = new BatteryUse();
        var steps = readings.Select(r => use.Add(r.Km, r.Soc, r.Charging)).OfType<BatteryUse.Step>().ToList();
        return (Math.Round(steps.Sum(s => s.Percent), 2), steps.Any(s => s.Unseen));
    }

    [Fact]
    public void Driving_IsWhatTheBatteryLost_LessWhatRegenerationPutBack() =>
        Assert.Equal((9, false), Total((100, 80, false), (110, 75, false), (112, 76, false), (120, 71, false)));

    [Fact]
    public void ACharge_IsNotUse_AndTheDrivesAroundItAre() =>
        Assert.Equal((12, false), Total(
            (100, 50, false), (110, 45, false), (110, 45, true), (110, 80, true), (110, 80, false), (120, 73, false)));

    [Fact]
    public void AFallOnTheWayOntoTheCharger_IsUse() =>
        Assert.Equal((3, false), Total((100, 50, false), (101, 47, true), (101, 60, true)));

    [Fact]
    public void ADriveACharge_Hides_IsReported() =>
        // 42 km nobody saw, and the car is next heard from when it is charging already.
        Assert.True(Total((100, 31, false), (142, 39.8, true), (142, 80, true)).Unseen);

    [Fact]
    public void ADriveAwayFromTheCharger_BeforeTheFirstReading_IsReported() =>
        Assert.True(Total((100, 60, true), (120, 92, false)).Unseen);

    [Fact]
    public void AClimbBetweenTwoPlaces_IsAChargeNobodySaw() =>
        Assert.True(Total((100, 40, false), (130, 85, false)).Unseen);

    [Fact]
    public void AClimbAFewHundredMetresFurther_IsACharge_ThatHidesNothing() =>
        Assert.Equal((2, false), Total((1040, 54, false), (1040, 52, false), (1040.5, 90, false)));

    [Theory]
    [InlineData(300, 5, true)]      // a fast charge on the way that put most of it back
    [InlineData(300, 60, false)]    // the whole way on what it had
    [InlineData(15, 0.5, false)]    // a few minutes downhill
    public void ALongWayOnNextToNothing_HadAChargeInIt(double km, double percent, bool unseen) =>
        Assert.Equal(unseen, Total((1000, 90, false), (1000 + km, 90 - percent, false)).Unseen);

    [Fact]
    public void AnOldPollSentAgain_IsLeftOut()
    {
        // As in ChargeSessionHistory's test: the gateway starts again and repeats the charge's first poll.
        var use = new BatteryUse();
        var steps = new[]
        {
            use.Add(100, 40, true, At(8)), use.Add(100, 80, false, At(12)),
            use.Add(100, 40, true, At(8)), use.Add(100, 80, false, At(12)), use.Add(110, 76, false, At(14)),
        };

        Assert.Equal(4, steps.Sum(s => s?.Percent ?? 0));
    }

    [Fact]
    public void ACarThatMoved_IsOffTheCharger_WithoutAReadingSayingSo() =>
        Assert.Equal((6, false), Total((100, 80, true), (101.5, 78, null), (103, 76, null), (110, 74, null)));

    [Fact]
    public void AClimbWhileParked_IsACharge_HoweverItCame() =>
        // A point at a time looks like regeneration until it adds up to a charge.
        Assert.Equal((0, false), Total((100, 50, false), (100, 51, false), (100, 52.5, false), (100, 54.5, false)));

    [Fact]
    public void WhatAParkedCarLoses_IsUse() =>
        Assert.Equal((1.2, false), Total((100, 50, false), (null, 49.4, null), (null, 48.8, null)));

    [Fact]
    public void AReadingWithoutAStateOfCharge_AddsNothing()
    {
        var use = new BatteryUse();
        Assert.Null(use.Add(100, 50, false));
        Assert.Null(use.Add(110, null, null));
        Assert.Null(use.Add(110, double.NaN, null));
        Assert.Equal(new BatteryUse.Step(4, false), use.Add(null, 46, null));
    }

    [Theory]
    [InlineData(10.0, 54.0, 5.4)]
    [InlineData(-0.4, 54.0, 0.0)]    // more put back than used: nothing, not less than nothing
    [InlineData(10.0, null, null)]
    [InlineData(10.0, 0.0, null)]
    public void Kwh_IsOnTheCapacityTheCarReports(double percent, double? capacity, double? expected) =>
        Assert.Equal(expected, BatteryUse.Kwh(percent, capacity));

    // ── The daily statistics ─────────────────────────────────────────────────

    private static TelemetryHistoryPoint Reading(
        DateTime at, double? soc, double? odometer, bool? charging = false, double? counter = null, double? distance = null) =>
        new(at, null, soc, counter, null, null, charging, null, null, null, null, distance, null, null, 54, null, null, odometer);

    private static IReadOnlyList<DailyStat> Days(bool bev, params TelemetryHistoryPoint[] readings)
    {
        var builder = new DailyStatsBuilder(TimeZoneInfo.Utc, Today.AddDays(-1), Today, Today, energyFromBattery: bev);
        foreach (var reading in readings) builder.Add(reading);
        return builder.Build();
    }

    [Fact]
    public void ADayWithoutCounters_IsReadOffTheOdometerAndTheBattery()
    {
        var days = Days(true,
            Reading(At(20, day: 6), 60, 1000),
            Reading(At(9, day: 7), 50, 1040),
            Reading(At(12, day: 7), 80, 1040, true),
            Reading(At(18, day: 7), 80, 1040),
            Reading(At(19, day: 7), 75, 1060),
            Reading(At(8), 74, 1060));

        // 15 points and 60 km yesterday, the drive since the evening before included.
        Assert.Equal((8.1, 60.0), (days[0].CounterTotal, days[0].DistanceKm));
        Assert.Equal((0.54, 0.0), (days[1].CounterTotal, days[1].DistanceKm));
    }

    [Fact]
    public void ADayAChargeHidPartOf_HasItsDistance_AndNoEnergy()
    {
        var day = Days(true, Reading(At(8), 31, 1000), Reading(At(13), 40, 1042, true), Reading(At(17), 82, 1048))[1];

        Assert.Equal(48, day.DistanceKm);
        Assert.Null(day.CounterTotal);
    }

    [Fact]
    public void TheCarsOwnCounters_AreKept()
    {
        var day = Days(true,
            Reading(At(8), 80, 1000, counter: 0, distance: 0), Reading(At(9), 70, 1041, counter: 5.1, distance: 40))[1];

        Assert.Equal((5.1, 40.0), (day.CounterTotal, day.DistanceKm));
    }

    [Fact]
    public void AHybrid_GetsTheDistance_ButNoEnergyFromItsBattery()
    {
        var day = Days(false, Reading(At(8), 80, 1000), Reading(At(9), 60, 1040))[1];

        Assert.Equal(40, day.DistanceKm);
        Assert.Null(day.CounterTotal);
    }

    // ── The current state ────────────────────────────────────────────────────

    private static async Task<TelemetrySnapshot> CurrentAsync(string vehicleType, params TelemetrySnapshot[] rows)
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001", Settings = new VehicleSettings { VehicleType = vehicleType } };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync();
        foreach (var row in rows) row.VehicleId = vehicle.Id;
        db.TelemetrySnapshots.AddRange(rows);
        await db.SaveChangesAsync();
        return (await new TelemetryRepository(db, time: new FixedTimeProvider(Now))
            .GetCurrentStateAsync(vehicle.Id, TestContext.Current.CancellationToken))!;
    }

    private static TelemetrySnapshot Poll(DateTime at, double odometer, double soc, bool charging = false) =>
        new() { RecordedAt = at, OdometerKm = odometer, EvSocPercent = soc, IsCharging = charging, HvTotalCapacityKwh = 54 };

    [Fact]
    public async Task GetCurrentState_ACarThatCountsNothing_GetsTodayAndTheChargeWorkedOut()
    {
        var state = await CurrentAsync("bev",
            Poll(At(20, day: 7), 1000, 60),
            Poll(At(8), 1020, 55),
            Poll(At(10), 1020, 90, charging: true),
            Poll(At(12), 1020, 90),
            Poll(At(17), 1050, 80));

        Assert.Equal((50.0, 8.1), (state.MileageOfTheDay, state.PowerUsageOfDay));
        Assert.Equal((30.0, 5.4), (state.MileageSinceLastCharge, state.PowerUsageSinceLastCharge));
        Assert.True(state is
        {
            MileageOfTheDayCalculated: true, PowerUsageOfDayCalculated: true,
            MileageSinceLastChargeCalculated: true, PowerUsageSinceLastChargeCalculated: true,
        });
    }

    [Fact]
    public async Task GetCurrentState_ALaterChargeNobodySaw_LeavesNoEnergySinceTheKnownOne()
    {
        var state = await CurrentAsync("bev",
            Poll(At(10, day: 6), 1000, 75, charging: true),
            Poll(At(12, day: 6), 1000, 80),
            Poll(At(12, day: 7), 1200, 40),
            Poll(At(20, day: 7), 1230, 80),
            Poll(At(17), 1260, 70));

        Assert.Equal(260, state.MileageSinceLastCharge);
        Assert.Null(state.PowerUsageSinceLastCharge);
        Assert.Equal((30.0, 5.4), (state.MileageOfTheDay, state.PowerUsageOfDay));
    }

    [Fact]
    public async Task GetCurrentState_FirstSeenDownTheRoad_AfterAChargeTheCarDated_HasNoEnergy()
    {
        var after = Poll(At(9), 1050, 75);
        after.ChargingLastEndAt = At(6);
        var state = await CurrentAsync("bev", Poll(At(4), 1000, 70, charging: true), after, Poll(At(17), 1060, 73));

        Assert.Equal(60, state.MileageSinceLastCharge);
        Assert.Null(state.PowerUsageSinceLastCharge);
    }

    [Fact]
    public async Task GetCurrentState_ReadingsWithoutAChargingFlag_StillCountFromTheCharge()
    {
        TelemetrySnapshot Unflagged(TelemetrySnapshot row)
        {
            row.IsCharging = null;
            return row;
        }
        var state = await CurrentAsync("bev",
            Poll(At(8), 1000, 90, charging: true),
            Unflagged(Poll(At(9), 1001.5, 88)),
            Unflagged(Poll(At(10), 1030, 80)),
            Poll(At(11), 1035, 79));

        Assert.Equal((35.0, 4.86), (state.MileageSinceLastCharge, state.PowerUsageSinceLastCharge));
    }

    [Fact]
    public async Task GetCurrentState_AnOldPollOfAParkedCar_IsNoCharge()
    {
        TelemetrySnapshot Stamped(DateTime at, double soc, DateTime poll, double? km = null) => new()
        {
            RecordedAt = at,
            OdometerKm = km,
            EvSocPercent = soc,
            IsCharging = false,
            LastChargeStateAt = poll,
            HvTotalCapacityKwh = 54,
        };
        var state = await CurrentAsync("bev",
            Stamped(At(8), 80, At(8), 1000), Stamped(At(12), 50, At(12), 1100),
            Stamped(At(13), 80, At(8)), Stamped(At(13, 1), 50, At(12)));

        Assert.Null(state.MileageSinceLastCharge);
        Assert.Null(state.PowerUsageSinceLastCharge);
        Assert.Equal(16.2, state.PowerUsageOfDay);
    }

    [Fact]
    public void AHybridDrivingOnItsBattery_HasUsedNoFuelYet_RatherThanAnUnknownAmount()
    {
        var day = Days(false,
            Reading(At(8), 60, 1000, counter: 0, distance: 0), Reading(At(9), 55, 1001, counter: 0, distance: 1.2))[1];

        Assert.Equal((0.0, 1.2), (day.CounterTotal, day.DistanceKm));
    }

    [Fact]
    public async Task GetCurrentState_AnOldPollInANewRow_ChangesNothing()
    {
        TelemetrySnapshot Stamped(TelemetrySnapshot row, DateTime at)
        {
            row.LastChargeStateAt = at;
            return row;
        }
        var state = await CurrentAsync("bev",
            Stamped(Poll(At(8), 1000, 40, charging: true), At(8)),
            Stamped(Poll(At(12), 1000, 80), At(12)),
            Stamped(Poll(At(14), 1000, 40, charging: true), At(8)),
            Stamped(Poll(At(14, 1), 1000, 80), At(12)),
            Stamped(Poll(At(17), 1030, 70), At(17)));

        Assert.Equal((5.4, 5.4), (state.PowerUsageOfDay, state.PowerUsageSinceLastCharge));
    }

    [Fact]
    public async Task GetDailyStats_FollowsACorrectedDrivetrain_OnDaysAlreadyRemembered()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001", Settings = new VehicleSettings { VehicleType = "bev" } };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        foreach (var row in new[] { Poll(At(8, day: 6), 1000, 80), Poll(At(9, day: 6), 1050, 65) })
        {
            row.VehicleId = vehicle.Id;
            db.TelemetrySnapshots.Add(row);
        }
        await db.SaveChangesAsync(ct);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var repo = new TelemetryRepository(db, cache: cache, time: new FixedTimeProvider(Now));
        async Task<double?> Energy() => (await repo.GetDailyStatsAsync(
            vehicle.Id, new(2026, 11, 6), new(2026, 11, 6), TimeZoneInfo.Utc, Today, ct))[0].CounterTotal;

        Assert.Equal(8.1, await Energy());
        vehicle.Settings.VehicleType = "hev";
        await db.SaveChangesAsync(ct);
        Assert.Null(await Energy());
    }

    [Fact]
    public async Task GetCurrentState_ACarThatCounts_KeepsItsOwnFigures()
    {
        var counted = Poll(At(17), 1050, 80);
        (counted.MileageOfTheDay, counted.PowerUsageOfDay) = (31, 4.4);
        (counted.MileageSinceLastCharge, counted.PowerUsageSinceLastCharge) = (30, 4.2);
        var state = await CurrentAsync("bev", Poll(At(10), 1020, 90, charging: true), Poll(At(12), 1020, 90), counted);

        Assert.Equal((31.0, 4.4), (state.MileageOfTheDay, state.PowerUsageOfDay));
        Assert.Equal((30.0, 4.2), (state.MileageSinceLastCharge, state.PowerUsageSinceLastCharge));
        Assert.False(state.MileageOfTheDayCalculated || state.PowerUsageOfDayCalculated
            || state.MileageSinceLastChargeCalculated || state.PowerUsageSinceLastChargeCalculated);
    }

    [Fact]
    public async Task GetCurrentState_DrivenOffTheChargerUnseen_HasTheDistances_AndNoEnergy()
    {
        var state = await CurrentAsync("bev",
            Poll(At(20, day: 7), 1000, 60), Poll(At(10), 1000, 70, charging: true), Poll(At(17), 1050, 80));

        Assert.Equal((50.0, 50.0), (state.MileageOfTheDay, state.MileageSinceLastCharge));
        Assert.Null(state.PowerUsageOfDay);
        Assert.Null(state.PowerUsageSinceLastCharge);
    }

    [Theory]
    [InlineData("hev")]
    [InlineData("phev")]
    public async Task GetCurrentState_AHybrid_GetsTheDistance_ButNoEnergyFromItsBattery(string type)
    {
        var state = await CurrentAsync(type, Poll(At(20, day: 7), 1000, 60), Poll(At(17), 1050, 40));

        Assert.Equal(50, state.MileageOfTheDay);
        Assert.Null(state.PowerUsageOfDay);
    }

    [Fact]
    public async Task GetCurrentState_NotDrivenToday_IsNothingSoFar_NotUnknown()
    {
        var state = await CurrentAsync("bev", Poll(At(20, day: 7), 1000, 60));

        Assert.Equal((0.0, 0.0), (state.MileageOfTheDay, state.PowerUsageOfDay));
    }

    [Theory]
    [InlineData(nameof(TelemetrySnapshot.MileageOfTheDayCalculated))]
    [InlineData(nameof(TelemetrySnapshot.PowerUsageOfDayCalculated))]
    [InlineData(nameof(TelemetrySnapshot.PowerUsageSinceLastChargeCalculated))]
    public void TheCalculatedFlags_AreNotReadingsToMergeOrExport(string flag) =>
        Assert.DoesNotContain(TelemetryFields.Mergeable, p => p.Name == flag);

    // Old readings are folded a quarter of an hour at a time.
    [Fact]
    public void Compaction_KeepsTheLastReadingBeforeACharge_SoTheDriveToItStillCounts()
    {
        var arrived = Poll(At(8, 2), 1010, 45);
        arrived.Id = 1;
        var charging = Poll(At(8, 10), 1010, 47, charging: true);
        charging.Id = 2;

        Assert.Empty(TelemetryCompaction.Fold([arrived, charging]));
    }
}
