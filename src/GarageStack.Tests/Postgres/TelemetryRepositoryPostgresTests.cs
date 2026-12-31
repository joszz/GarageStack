using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Extensions;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GarageStack.Tests;

// The telemetry queries as PostgreSQL runs them: the "any field set" filters built from the model,
// the partial update a merged MQTT message makes, and the NOTIFY every write sends the Api.
public class TelemetryRepositoryPostgresTests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    private static async Task<int> AddVehicleAsync(AppDbContext db, CancellationToken ct, string? vehicleType = null)
    {
        var vehicle = new Vehicle
        {
            Vin = "FAKEVN00000000001",
            Settings = vehicleType is null ? null : new VehicleSettings { VehicleType = vehicleType },
        };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        return vehicle.Id;
    }

    [Fact]
    public async Task TheClimateShareOfAPeriod_CountsInOneQueryWithoutAnUnorderedFirst()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddMinutes(-3), ClimateOn = true },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddMinutes(-2), ClimateOn = false },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddMinutes(-1), FuelLevelPercent = 50 },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddDays(-30), ClimateOn = true });
        await db.SaveChangesAsync(ct);
        var repo = new TelemetryRepository(db);

        var stats = await repo.GetAggregateStatsAsync(vehicleId, Now.AddDays(-1), Now, ct);
        var empty = await repo.GetAggregateStatsAsync(vehicleId, Now.AddDays(1), Now.AddDays(2), ct);

        Assert.Equal(new VehicleAggregateStats(50, 1, 2), stats);
        Assert.Equal(new VehicleAggregateStats(null, 0, 0), empty);
    }

    [Fact]
    public async Task WhatTheRecorderReadsToAnchorATrip_TranslatesToSql()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct);
        var parkedAt = new DateTime(2026, 1, 1, 18, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = parkedAt, Latitude = 51.60, Longitude = 5.10, Speed = 0 },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = parkedAt.AddHours(13), BatteryVoltage = 12.6 },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = parkedAt.AddHours(13.2), Latitude = 51.65, Longitude = 5.10, Speed = 50 });
        await db.SaveChangesAsync(ct);
        var repo = new TelemetryRepository(db);

        Assert.Equal(
            new TripPoint(parkedAt, 51.60, 5.10, 0),
            await repo.GetLastGpsFixBeforeAsync(vehicleId, parkedAt.AddHours(13.2), ct));
        Assert.Equal(
            [parkedAt.AddHours(13)],
            await repo.GetReportTimesAsync(vehicleId, parkedAt, parkedAt.AddHours(13.2), 10, ct));
    }

    [Fact]
    public async Task TheTemperaturesOfAPeriod_TranslateToSql()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct);
        var noon = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = noon.AddHours(-5), ExteriorTemperature = 20 },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = noon.AddMinutes(1), ExteriorTemperature = 0, InteriorTemperature = 18, EngineRunning = false },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = noon.AddMinutes(31), ExteriorTemperature = 19, InteriorTemperature = 21, EngineRunning = true });
        await db.SaveChangesAsync(ct);

        var points = await new TelemetryRepository(db).GetTemperaturesAsync(vehicleId, noon, noon.AddHours(1), ct);

        Assert.Equal([new TemperaturePoint(noon, 18, null), new TemperaturePoint(noon.AddMinutes(30), 21, 19)], points);
    }

    [Fact]
    public async Task AMergedMessage_UpdatesOnlyItsOwnFields()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct);
        var id = await new TelemetryRepository(db).AddAsync(
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now, FuelLevelPercent = 60, BatteryVoltage = 12.6 }, ct);

        await using (var merging = database.CreateContext())
            await new TelemetryRepository(merging).MergeIntoAsync(
                id, new TelemetrySnapshot { VehicleId = vehicleId, FuelLevelPercent = 55, EvSocPercent = 80 }, ct);

        await using var check = database.CreateContext();
        var row = await check.TelemetrySnapshots.SingleAsync(ct);
        Assert.Equal((55.0, 80.0, 12.6), (row.FuelLevelPercent, row.EvSocPercent, row.BatteryVoltage));
    }

    [Fact]
    public async Task AMessageForARowThatIsGone_BecomesARowOfItsOwn()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct);

        await new TelemetryRepository(db).MergeIntoAsync(
            999_999, new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now, FuelLevelPercent = 70 }, ct);

        await using var check = database.CreateContext();
        Assert.Equal(70, (await check.TelemetrySnapshots.SingleAsync(ct)).FuelLevelPercent);
    }

    [Fact]
    public async Task TheMergedLatest_FillsInThePositionAndTheSchedules_FromOlderRows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct);
        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicleId,
            RecordedAt = Now.AddDays(-20),
            ChargingScheduleMode = "UNTIL_CONFIGURED_TIME",
        });
        db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddDays(-10), Latitude = 52.37, Longitude = 4.89 });
        db.TelemetrySnapshots.AddRange(Enumerable.Range(0, 250).Select(i => new TelemetrySnapshot
        {
            VehicleId = vehicleId,
            RecordedAt = Now.AddMinutes(-i),
            EvSocPercent = 70,
            BatteryVoltage = 12.5,
        }));
        await db.SaveChangesAsync(ct);

        var merged = await new TelemetryRepository(db).GetMergedLatestAsync(vehicleId, ct);

        Assert.Equal((70.0, 52.37, 4.89), (merged!.EvSocPercent, merged.Latitude, merged.Longitude));
        Assert.Equal("UNTIL_CONFIGURED_TIME", merged.ChargingScheduleMode);
    }

    [Fact]
    public async Task TheDailyStatistics_ReadEveryChartFieldPerLocalDay()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct);
        var amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
        var day = new DateOnly(2026, 3, 2);
        var nine = new DateTime(2026, 3, 2, 8, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = nine, EvSocPercent = 50, PowerUsageOfDay = 1.5, TyrePressureFrontLeft = 2.4 },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = nine.AddHours(4), EvSocPercent = 30, PowerUsageOfDay = 4.0 },
            // A position alone says nothing about the day's figures.
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = nine.AddHours(5), Latitude = 52, Longitude = 5 });
        await db.SaveChangesAsync(ct);

        var stats = await new TelemetryRepository(db).GetDailyStatsAsync(vehicleId, day, day, amsterdam, day.AddDays(1), ct);

        var stat = Assert.Single(stats);
        Assert.Equal((40.0, 4.0, 2.4), (stat.EvSocPercent, stat.CounterTotal, stat.TyrePressureFrontLeft));
    }

    [Fact]
    public async Task TheCurrentState_WorksOutWhatTheCarDoesNotCount()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct);
        (await db.Vehicles.SingleAsync(ct)).Settings = new VehicleSettings { VehicleType = "bev" };
        var noon = new DateTime(2026, 3, 2, 12, 0, 0, DateTimeKind.Utc);
        TelemetrySnapshot Poll(int hours, double km, double soc, bool charging = false) => new()
        {
            VehicleId = vehicleId,
            RecordedAt = noon.AddHours(hours),
            OdometerKm = km,
            EvSocPercent = soc,
            IsCharging = charging,
            HvTotalCapacityKwh = 54,
        };
        db.TelemetrySnapshots.AddRange(
            Poll(-16, 1000, 60), Poll(-4, 1020, 55), Poll(-2, 1020, 90, charging: true), Poll(0, 1020, 90), Poll(5, 1050, 80));
        await db.SaveChangesAsync(ct);

        var repo = new TelemetryRepository(db, time: new FixedTimeProvider(noon.AddHours(6)));
        var state = await repo.GetCurrentStateAsync(vehicleId, ct);
        var day = Assert.Single(await repo.GetDailyStatsAsync(
            vehicleId, new(2026, 3, 2), new(2026, 3, 2), TimeZoneInfo.Utc, new(2026, 3, 2), ct));

        Assert.Equal((50.0, 8.1, 30.0, 5.4), (state!.MileageOfTheDay, state.PowerUsageOfDay,
            state.MileageSinceLastCharge, state.PowerUsageSinceLastCharge));
        Assert.Equal((50.0, 8.1), (day.DistanceKm, day.CounterTotal));
    }

    [Fact]
    public async Task EveryWrite_TellsTheApi_OverNotify()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct);
        await using var listener = new NpgsqlConnection(database.ConnectionString);
        await listener.OpenAsync(ct);
        var heard = new TaskCompletionSource<NpgsqlNotificationEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        listener.Notification += (_, e) => heard.TrySetResult(e);
        await using (var listen = new NpgsqlCommand($"LISTEN {PgChannels.TelemetryUpdated}", listener))
            await listen.ExecuteNonQueryAsync(ct);

        await new TelemetryRepository(db).AddAsync(new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now, EvSocPercent = 1 }, ct);
        await listener.WaitAsync(TimeSpan.FromSeconds(5), ct);

        var notification = await heard.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
        Assert.Equal((PgChannels.TelemetryUpdated, vehicleId.ToString()), (notification.Channel, notification.Payload));
    }

    [Fact]
    public async Task TheDistanceSinceTheLastCharge_ForACarThatDoesNotReportIt_TranslatesToSql()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct, "bev");
        // The charge nine days ago is the one before the last, which the newest charging reading outranks.
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddDays(-3), OdometerKm = 2900 },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddDays(-2), IsCharging = true },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddDays(-9), IsCharging = true },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddDays(-2).AddHours(4), IsCharging = false },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddHours(-1), OdometerKm = 2951 });
        await db.SaveChangesAsync(ct);

        var merged = await new TelemetryRepository(db).GetCurrentStateAsync(vehicleId, ct);

        Assert.Equal(51, merged!.MileageSinceLastCharge);
    }

    [Fact]
    public async Task TheDistanceSinceAChargeNoReadingCaught_ReadsTheStateOfChargeAsPostgresRunsIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct, "bev");
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddDays(-2), EvSocPercent = 83.3, OdometerKm = 2858 },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddDays(-1), EvSocPercent = 90 },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddHours(-1), OdometerKm = 2900 });
        await db.SaveChangesAsync(ct);

        var merged = await new TelemetryRepository(db).GetCurrentStateAsync(vehicleId, ct);

        Assert.Equal(42, merged!.MileageSinceLastCharge);
        Assert.True(merged.MileageSinceLastChargeCalculated);
    }

    // The date from which readings count is the oldest there can be, which Postgres has to take too.
    [Theory]
    [InlineData(31.0, true)]
    [InlineData(4.0, false)]
    public async Task AParkedZeroOutside_IsToldFromAMeasuredOne_AsPostgresRunsIt(double before, bool unmeasured)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct, "bev");
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddHours(-3), ExteriorTemperature = before, EngineRunning = true },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddHours(-2), ExteriorTemperature = 0, EngineRunning = false },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddHours(-1), ExteriorTemperature = 0, EngineRunning = false });
        await db.SaveChangesAsync(ct);

        var current = await new TelemetryRepository(db).GetCurrentStateAsync(vehicleId, ct);

        Assert.Equal((unmeasured ? null : 0.0, unmeasured), (current!.ExteriorTemperature, current.ExteriorTemperatureUnmeasured));
    }

    [Fact]
    public async Task GetCurrentState_OneLow12VReading_KeepsTheVoltageHeldBeforeIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct, "bev");
        db.TelemetrySnapshots.AddRange(new[] { 12.0, 12.0, 12.0, 11.9 }.Select((volts, i) => new TelemetrySnapshot
        {
            VehicleId = vehicleId,
            RecordedAt = Now.AddMinutes((i - 4) * 2.5),
            LastVehicleStateAt = Now.AddMinutes((i - 4) * 2.5),
            BatteryVoltage = volts,
        }));
        await db.SaveChangesAsync(ct);

        var current = await new TelemetryRepository(db).GetCurrentStateAsync(vehicleId, ct);

        Assert.Equal((11.9, 12.0), (current!.BatteryVoltage, current.BatteryVoltageSustained));
    }

    // #570: the week of range and state of charge is read as one aggregate.
    [Fact]
    public async Task ARatedElectricRange_IsToldFromAWeekOfReadings_AsPostgresRunsIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct, "phev");
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddDays(-3), ElectricRangeKm = 120, EvSocPercent = 100 },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddDays(-1), ElectricRangeKm = 119, EvSocPercent = 55 },
            new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = Now.AddHours(-1), ElectricRangeKm = 120, EvSocPercent = 17.6 });
        await db.SaveChangesAsync(ct);

        var current = await new TelemetryRepository(db).GetCurrentStateAsync(vehicleId, ct);

        Assert.Equal(21, current!.ElectricRangeKm);
        Assert.True(current.ElectricRangeEstimated);
    }
}
