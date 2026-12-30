using System.Globalization;
using GarageStack.Api.Services;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace GarageStack.Tests;

public class TelemetryRepositoryTests
{
    private static AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    // ── GPS fixes ────────────────────────────────────────────────────────────

    private static TelemetrySnapshot MakePoint(int vehicleId, DateTime at, double lat, double lon, double? speed) =>
        new() { VehicleId = vehicleId, RecordedAt = at, Latitude = lat, Longitude = lon, Speed = speed };

    [Fact]
    public async Task GetBatteryLevelAt_MergesLatestNonNullFieldsAtOrBeforeTheRequestedTime()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var at = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = at.AddMinutes(-3), EvSocPercent = 80 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = at.AddMinutes(-2), HvSocKwh = 48 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = at.AddMinutes(-1), HvTotalCapacityKwh = 60 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = at.AddMinutes(1), EvSocPercent = 50 });
        await db.SaveChangesAsync(ct);

        var reading = await new TelemetryRepository(db).GetBatteryLevelAtAsync(vehicle.Id, at, ct);

        Assert.Equal(new BatteryLevel(80, 48, 60), reading);
    }

    [Fact]
    public async Task GetFirstOdometerSince_IsThisCarsOldestReadingInTheWindow()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        var other = new Vehicle { Vin = "FAKEVN00000000002" };
        db.Vehicles.AddRange(vehicle, other);
        await db.SaveChangesAsync(ct);

        var since = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = since.AddDays(-1), OdometerKm = 900 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = since.AddDays(1), EvSocPercent = 80 },
            new TelemetrySnapshot { VehicleId = other.Id, RecordedAt = since.AddDays(1), OdometerKm = 5 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = since.AddDays(2), OdometerKm = 1000 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = since.AddDays(3), OdometerKm = 1100 });
        await db.SaveChangesAsync(ct);
        var repository = new TelemetryRepository(db);

        Assert.Equal(new(since.AddDays(2), 1000), await repository.GetFirstOdometerSinceAsync(vehicle.Id, since, ct));
        Assert.Null(await repository.GetFirstOdometerSinceAsync(vehicle.Id, since.AddDays(4), ct));
    }

    // A kWh reading from before last night's charge would set the trip's start against another
    // moment than its level, and the trip could read as having gained energy.
    [Fact]
    public async Task GetBatteryLevelAt_LeavesOutALevelFromLongBeforeTheNewestButKeepsTheCapacity()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var at = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = at.AddDays(-3), HvTotalCapacityKwh = 60 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = at.AddHours(-9), HvSocKwh = 20 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = at.AddMinutes(-5), EvSocPercent = 80 });
        await db.SaveChangesAsync(ct);

        var reading = await new TelemetryRepository(db).GetBatteryLevelAtAsync(vehicle.Id, at, ct);

        Assert.Equal(new BatteryLevel(80, null, 60), reading);
    }

    [Fact]
    public async Task GetBatteryLevelAt_IsNullWithoutAnyBatteryReading()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        var at = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = at.AddMinutes(-1), BatteryVoltage = 12.6 });
        await db.SaveChangesAsync(ct);

        Assert.Null(await new TelemetryRepository(db).GetBatteryLevelAtAsync(vehicle.Id, at, ct));
    }

    [Fact]
    public async Task GetGpsFixes_ReturnsPositionedRowsFromFromUpToTo_OldestFirst()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            MakePoint(vehicle.Id, t0.AddMinutes(-1), 51.49, 0.0, 50),
            MakePoint(vehicle.Id, t0.AddMinutes(2), 51.52, 0.0, null),
            MakePoint(vehicle.Id, t0, 51.50, 0.0, 50),
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(1), BatteryVoltage = 12.6 },
            MakePoint(vehicle.Id, t0.AddMinutes(10), 51.60, 0.0, 50),
            MakePoint(vehicle.Id + 1, t0.AddMinutes(3), 51.53, 0.0, 50));
        await db.SaveChangesAsync(ct);

        var fixes = await new TelemetryRepository(db).GetGpsFixesAsync(vehicle.Id, t0, t0.AddMinutes(10), ct);

        Assert.Equal(
            [new TripPoint(t0, 51.50, 0.0, 50), new TripPoint(t0.AddMinutes(2), 51.52, 0.0, null)],
            fixes);
    }

    [Fact]
    public async Task GetFirstGpsFixAt_IsTheOldestRowCarryingAPosition()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var repo = new TelemetryRepository(db);
        db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0, BatteryVoltage = 12.6 });
        await db.SaveChangesAsync(ct);

        Assert.Null(await repo.GetFirstGpsFixAtAsync(vehicle.Id, ct));

        db.TelemetrySnapshots.AddRange(
            MakePoint(vehicle.Id, t0.AddHours(2), 51.50, 0.0, 0),
            MakePoint(vehicle.Id, t0.AddHours(1), 51.50, 0.0, 0));
        await db.SaveChangesAsync(ct);

        Assert.Equal(t0.AddHours(1), await repo.GetFirstGpsFixAtAsync(vehicle.Id, ct));
    }

    [Fact]
    public async Task GetLastGpsFixBefore_IsTheNewestPositionedRowBeforeTheTime()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var repo = new TelemetryRepository(db);
        db.TelemetrySnapshots.AddRange(
            MakePoint(vehicle.Id, t0.AddMinutes(-20), 51.49, 0.0, 50),
            MakePoint(vehicle.Id, t0.AddMinutes(-10), 51.50, 0.0, 0),
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(-5), BatteryVoltage = 12.6 },
            MakePoint(vehicle.Id, t0, 51.60, 0.0, 50),
            MakePoint(vehicle.Id + 1, t0.AddMinutes(-1), 51.53, 0.0, 0));
        await db.SaveChangesAsync(ct);

        Assert.Equal(new TripPoint(t0.AddMinutes(-10), 51.50, 0.0, 0), await repo.GetLastGpsFixBeforeAsync(vehicle.Id, t0, ct));
        Assert.Null(await repo.GetLastGpsFixBeforeAsync(vehicle.Id, t0.AddMinutes(-20), ct));
    }

    [Fact]
    public async Task GetReportTimes_AreEveryRowBetweenTheTimes_NewestFirstAndCapped()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var repo = new TelemetryRepository(db);
        db.TelemetrySnapshots.AddRange(
            MakePoint(vehicle.Id, t0, 51.50, 0.0, 0),
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(1), BatteryVoltage = 12.6 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(2), OdometerKm = 100 },
            MakePoint(vehicle.Id, t0.AddMinutes(3), 51.51, 0.0, 50),
            new TelemetrySnapshot { VehicleId = vehicle.Id + 1, RecordedAt = t0.AddMinutes(2), BatteryVoltage = 12.6 });
        await db.SaveChangesAsync(ct);

        Assert.Equal([t0.AddMinutes(2), t0.AddMinutes(1)], await repo.GetReportTimesAsync(vehicle.Id, t0, t0.AddMinutes(3), 10, ct));
        Assert.Equal([t0.AddMinutes(2)], await repo.GetReportTimesAsync(vehicle.Id, t0, t0.AddMinutes(3), 1, ct));
    }

    [Fact]
    public async Task GetBatteryVoltageAt_IsTheCarsLastVoltageAtOrBeforeTheTime()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var repo = new TelemetryRepository(db);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0, BatteryVoltage = 12.4 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(1), OdometerKm = 100 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(5), BatteryVoltage = 11.9 },
            new TelemetrySnapshot { VehicleId = vehicle.Id + 1, RecordedAt = t0.AddMinutes(2), BatteryVoltage = 10.5 });
        await db.SaveChangesAsync(ct);

        Assert.Null(await repo.GetBatteryVoltageAtAsync(vehicle.Id, t0.AddMinutes(-1), ct));
        Assert.Equal(12.4, await repo.GetBatteryVoltageAtAsync(vehicle.Id, t0.AddMinutes(3), ct));
        Assert.Equal(11.9, await repo.GetBatteryVoltageAtAsync(vehicle.Id, t0.AddMinutes(5), ct));
    }

    [Fact]
    public async Task GetChargeSessions_ReconstructsCompletedAndOngoingSessionsFromTransitions()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000009" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var start = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = start, IsCharging = false, EvSocPercent = 30 },
            new TelemetrySnapshot
            {
                VehicleId = vehicle.Id,
                RecordedAt = start.AddMinutes(1),
                IsCharging = true,
                ChargingLastStartAt = start.AddMinutes(1),
                OdometerKm = 10000,
                Latitude = 52.3676,
                Longitude = 4.9041,
                HvSocKwh = 20,
                ObcPowerSinglePhase = 7.2,
                ObcPowerThreePhase = 0,
            },
            new TelemetrySnapshot
            {
                VehicleId = vehicle.Id,
                RecordedAt = start.AddMinutes(2),
                EvSocPercent = 70,
                ChargingType = "AC",
                OdometerKm = 10001,
                HvSocKwh = 26,
                ObcPowerThreePhase = 11.0,
            },
            new TelemetrySnapshot
            {
                VehicleId = vehicle.Id,
                RecordedAt = start.AddMinutes(3),
                IsCharging = false,
                ChargingLastEndAt = start.AddMinutes(3),
                OdometerKm = 10002,
                HvSocKwh = 27,
            },
            new TelemetrySnapshot
            {
                VehicleId = vehicle.Id,
                RecordedAt = start.AddMinutes(4),
                IsCharging = true,
                EvSocPercent = 60,
                ChargingType = "DC",
                ChargingLastStartAt = start.AddMinutes(4),
                OdometerKm = 10002,
                HvSocKwh = 20,
            },
            new TelemetrySnapshot
            {
                VehicleId = vehicle.Id,
                RecordedAt = start.AddMinutes(5),
                EvSocPercent = 65,
                OdometerKm = 10022,
                HvSocKwh = 23,
            },
            new TelemetrySnapshot
            {
                VehicleId = vehicle.Id + 1,
                RecordedAt = start.AddMinutes(2),
                IsCharging = true,
            });
        await db.SaveChangesAsync(ct);

        var sessions = await new TelemetryRepository(db).GetChargeSessionsAsync(vehicle.Id, start.AddDays(-1), start.AddDays(1), ct);

        Assert.Collection(
            sessions,
            ongoing =>
            {
                Assert.Equal(start.AddMinutes(4), ongoing.StartedAt);
                Assert.Null(ongoing.EndedAt);
                Assert.Equal(60, ongoing.StartSocPercent);
                Assert.Equal(65, ongoing.EndSocPercent);
                Assert.Equal("DC", ongoing.ChargingType);
                Assert.Equal(10022, ongoing.OdometerKm);
                Assert.Equal(20, ongoing.StartBatteryKwh);
                Assert.Equal(23, ongoing.EndBatteryKwh);
            },
            completed =>
            {
                Assert.Equal(start.AddMinutes(1), completed.StartedAt);
                Assert.Equal(start.AddMinutes(3), completed.EndedAt);
                Assert.Equal(30, completed.StartSocPercent);
                Assert.Equal(70, completed.EndSocPercent);
                Assert.Equal("AC", completed.ChargingType);
                Assert.Equal(10002, completed.OdometerKm);
                Assert.Equal(52.3676, completed.Latitude);
                Assert.Equal(4.9041, completed.Longitude);
                Assert.Equal(20, completed.StartBatteryKwh);
                Assert.Equal(27, completed.EndBatteryKwh);
                Assert.Equal(7, completed.BatteryEnergyGainedKwh);
                Assert.Equal(11, completed.MaxPowerKw);
            });

        var curve = await new TelemetryRepository(db).GetChargePowerAsync(vehicle.Id, start.AddMinutes(1), start.AddMinutes(3), ct);
        Assert.Equal([7.2, 11.0], curve.Select(point => point.PowerKw));

        // A period that ends before the first session holds none of them.
        Assert.Empty(await new TelemetryRepository(db).GetChargeSessionsAsync(vehicle.Id, start.AddDays(-10), start.AddDays(-5), ct));
    }

    // An MG4 EV Urban sends 0 outside while parked without having measured it.
    [Theory]
    [InlineData(31.0, false, null)]
    [InlineData(2.0, false, 0.0)]
    [InlineData(31.0, true, 0.0)]
    [InlineData(null, false, null)]
    public async Task GetCurrentState_AZeroOutsideCountsWhenItWasMeasured(double? before, bool running, double? expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = DateTime.UtcNow.AddHours(-3), ExteriorTemperature = before, EngineRunning = true },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = DateTime.UtcNow.AddHours(-1), ExteriorTemperature = 0, EngineRunning = running });
        await db.SaveChangesAsync(ct);

        var repo = new TelemetryRepository(db);
        var current = await repo.GetCurrentStateAsync(vehicle.Id, ct);
        var merged = await repo.GetMergedLatestAsync(vehicle.Id, ct);

        Assert.Equal((expected, expected is null), (current!.ExteriorTemperature, current.ExteriorTemperatureUnmeasured));
        // The merged state stays what the car sent.
        Assert.Equal((0.0, false), (merged!.ExteriorTemperature, merged.ExteriorTemperatureUnmeasured));
    }

    // A reading of the car's own, or none at all, is not a 0 it failed to measure.
    [Theory]
    [InlineData(12.0)]
    [InlineData(null)]
    public async Task GetCurrentState_WithoutAZeroOutside_MarksNothing(double? outside)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = DateTime.UtcNow.AddHours(-1),
            ExteriorTemperature = outside,
            InteriorTemperature = 20,
            EngineRunning = false,
        });
        await db.SaveChangesAsync(ct);

        var current = await new TelemetryRepository(db).GetCurrentStateAsync(vehicle.Id, ct);

        Assert.Equal((outside, false), (current!.ExteriorTemperature, current.ExteriorTemperatureUnmeasured));
    }

    [Fact]
    public void TheUnmeasuredFlag_IsNotAReadingToStoreMergeOrExport()
    {
        const string flag = nameof(TelemetrySnapshot.ExteriorTemperatureUnmeasured);

        Assert.DoesNotContain(TelemetryFields.Mergeable, p => p.Name == flag);
        Assert.DoesNotContain(ZipExport.TelemetryColumns, p => p.Name == flag);
    }

    // ── RemoteTemperature regression tests ──────────────────────────────────
    // These cover the two-part bug: (1) HasData must not filter out rows whose
    // only non-null field is RemoteTemperature, and (2) the merge loop must
    // copy RemoteTemperature into the merged snapshot.

    [Fact]
    public async Task GetMergedLatest_SnapshotWithOnlyRemoteTemperature_IsNotFilteredOut()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = DateTime.UtcNow.AddMinutes(-5),
            RemoteTemperature = 21.5,
        });
        await db.SaveChangesAsync(ct);

        var result = await new TelemetryRepository(db).GetMergedLatestAsync(vehicle.Id, ct);

        Assert.NotNull(result);
        Assert.Equal(21.5, result.RemoteTemperature);
    }

    [Fact]
    public async Task GetMergedLatest_SnapshotWithOnlyIsAvailable_IsNotFilteredOut()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000003" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = DateTime.UtcNow.AddMinutes(-5),
            IsAvailable = true,
        });
        await db.SaveChangesAsync(ct);

        var result = await new TelemetryRepository(db).GetMergedLatestAsync(vehicle.Id, ct);

        Assert.NotNull(result);
        Assert.True(result.IsAvailable);
    }

    [Fact]
    public async Task GetMergedLatest_NewerFieldsInOlderRows_AreMergedIntoResult()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000004" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var now = DateTime.UtcNow;
        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = now.AddMinutes(-1),
            EvSocPercent = 80,
        });
        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = now.AddMinutes(-5),
            CurrentJourneyDistance = 12.5,
            ChargingType = "AC",
            BatteryHeating = true,
            Elevation = 55.0,
            ObcCurrent = 16.0,
        });
        await db.SaveChangesAsync(ct);

        var result = await new TelemetryRepository(db).GetMergedLatestAsync(vehicle.Id, ct);

        Assert.NotNull(result);
        Assert.Equal(80, result.EvSocPercent);
        Assert.Equal(12.5, result.CurrentJourneyDistance);
        Assert.Equal("AC", result.ChargingType);
        Assert.True(result.BatteryHeating);
        Assert.Equal(55.0, result.Elevation);
        Assert.Equal(16.0, result.ObcCurrent);
    }

    // 24 December in São Paulo runs from 03:00 UTC to 03:00 UTC on the 25th.
    [Theory]
    [InlineData("2026-12-24T22:30:00Z", "2026-12-25T00:05:00Z", 45.0)] // 19:30, seen at 21:05: still today
    [InlineData("2026-12-25T01:00:00Z", "2026-12-25T11:00:00Z", null)] // 22:00, seen at 08:00 the next day
    public async Task GetMergedLatest_DayCounters_FollowTheLocalDay(string recordedAt, string seenAt, double? expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = DateTimeOffset.Parse(recordedAt, CultureInfo.InvariantCulture).UtcDateTime,
            MileageOfTheDay = 45,
            PowerUsageOfDay = 45,
        });
        await db.SaveChangesAsync(ct);
        var clock = new FixedTimeProvider(DateTimeOffset.Parse(seenAt, CultureInfo.InvariantCulture))
        {
            Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"),
        };

        var result = await new TelemetryRepository(db, time: clock).GetMergedLatestAsync(vehicle.Id, ct);

        Assert.Equal(expected, result!.MileageOfTheDay);
        Assert.Equal(expected, result.PowerUsageOfDay);
    }

    [Fact]
    public async Task GetMergedLatest_JourneyDistanceCleared_WhenStationaryOverFiveMinutes()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000005" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var now = DateTime.UtcNow;
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now.AddMinutes(-1), EvSocPercent = 80 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now.AddMinutes(-6), Speed = 0, CurrentJourneyDistance = 15.2 }
        );
        await db.SaveChangesAsync(ct);

        var result = await new TelemetryRepository(db).GetMergedLatestAsync(vehicle.Id, ct);

        Assert.NotNull(result);
        Assert.Null(result.CurrentJourneyDistance);
    }

    [Fact]
    public async Task GetMergedLatest_JourneyDistanceCleared_WhenEngineOffOverFiveMinutes()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000007" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var now = DateTime.UtcNow;
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now.AddMinutes(-1), EngineRunning = false },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now.AddMinutes(-2), CurrentJourneyDistance = 15.2 }
        );
        await db.SaveChangesAsync(ct);

        var result = await new TelemetryRepository(db).GetMergedLatestAsync(vehicle.Id, ct);

        Assert.NotNull(result);
        Assert.Null(result.CurrentJourneyDistance);
    }

    [Fact]
    public async Task GetMergedLatest_JourneyDistanceKept_WhenRecentlyMoving()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000006" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var now = DateTime.UtcNow;
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now.AddMinutes(-1), Speed = 60, CurrentJourneyDistance = 8.3 }
        );
        await db.SaveChangesAsync(ct);

        var result = await new TelemetryRepository(db).GetMergedLatestAsync(vehicle.Id, ct);

        Assert.NotNull(result);
        Assert.Equal(8.3, result.CurrentJourneyDistance);
    }

    [Fact]
    public async Task GetMergedLatest_RemoteTemperatureInOlderRow_IsMergedIntoResult()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000002" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var now = DateTime.UtcNow;
        // Newer row has fuel level but no remote temperature.
        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = now.AddMinutes(-1),
            FuelLevelPercent = 80,
        });
        // Older row has remote temperature but nothing else.
        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = now.AddMinutes(-10),
            RemoteTemperature = 22.0,
        });
        await db.SaveChangesAsync(ct);

        var result = await new TelemetryRepository(db).GetMergedLatestAsync(vehicle.Id, ct);

        Assert.NotNull(result);
        Assert.Equal(80, result.FuelLevelPercent);   // from newer row
        Assert.Equal(22.0, result.RemoteTemperature); // merged from older row
    }

    [Fact]
    public async Task GetMergedLatest_ScheduleFieldsSurviveSaturatedMergeWindow()
    {
        // ChargingScheduleMode lives in an older row that sits beyond the 200-row
        // Take window. The fallback query must recover it.
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000008" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var baseTime = DateTime.UtcNow.AddDays(-1);

        // Row with schedule data, older than the 200-row window.
        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = baseTime,
            ChargingScheduleMode = "Timed",
            ChargingScheduleStartTime = "07:00",
            ChargingScheduleEndTime = "09:00",
            BatteryHeatingScheduleMode = "On",
            BatteryHeatingScheduleStartTime = "06:30",
        });

        // 201 newer rows that all lack scheduling fields, saturating the merge window.
        for (var i = 1; i <= 201; i++)
        {
            db.TelemetrySnapshots.Add(new TelemetrySnapshot
            {
                VehicleId = vehicle.Id,
                RecordedAt = baseTime.AddMinutes(i),
                EvSocPercent = 80,
            });
        }
        await db.SaveChangesAsync(ct);

        var result = await new TelemetryRepository(db).GetMergedLatestAsync(vehicle.Id, ct);

        Assert.NotNull(result);
        Assert.Equal("Timed", result.ChargingScheduleMode);
        Assert.Equal("07:00", result.ChargingScheduleStartTime);
        Assert.Equal("09:00", result.ChargingScheduleEndTime);
        Assert.Equal("On", result.BatteryHeatingScheduleMode);
        Assert.Equal("06:30", result.BatteryHeatingScheduleStartTime);
    }

    // ── GetMergedLatestAsync caching tests ───────────────────────────────────

    [Fact]
    public async Task GetMergedLatest_SecondCall_ReturnsCachedValue_WhenRowAddedOutsideRepository()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var repo = new TelemetryRepository(db, cache: cache);
        var now = DateTime.UtcNow;
        db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now.AddMinutes(-1), FuelLevelPercent = 50 });
        await db.SaveChangesAsync(ct);

        var first = await repo.GetMergedLatestAsync(vehicle.Id, ct);
        Assert.Equal(50, first!.FuelLevelPercent);

        // Added directly via the DbContext, bypassing AddAsync/MergeIntoAsync, so nothing
        // invalidates the cache entry populated above - the second call must still return it.
        db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now, FuelLevelPercent = 90 });
        await db.SaveChangesAsync(ct);

        var second = await repo.GetMergedLatestAsync(vehicle.Id, ct);
        Assert.Equal(50, second!.FuelLevelPercent);
    }

    [Fact]
    public async Task GetMergedLatest_AfterAddAsync_CacheIsInvalidated()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var vehicle = new Vehicle { Vin = "FAKEVN00000000002" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var repo = new TelemetryRepository(db, cache: cache);
        var now = DateTime.UtcNow;
        await repo.AddAsync(new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now.AddMinutes(-1), FuelLevelPercent = 50 }, ct);

        var first = await repo.GetMergedLatestAsync(vehicle.Id, ct);
        Assert.Equal(50, first!.FuelLevelPercent);

        // AddAsync invalidates the cache entry for this vehicle, so the next read must
        // reflect the new row instead of returning the stale cached snapshot.
        await repo.AddAsync(new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now, FuelLevelPercent = 90 }, ct);

        var second = await repo.GetMergedLatestAsync(vehicle.Id, ct);
        Assert.Equal(90, second!.FuelLevelPercent);
    }

    // ── GetAggregateStatsAsync tests ─────────────────────────────────────────

    [Fact]
    public async Task GetAggregateStats_NoSnapshotsWithClimateData_ReturnsNullPercentAndZeroCounts()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var now = DateTime.UtcNow;
        db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now, FuelLevelPercent = 50 });
        await db.SaveChangesAsync(ct);

        var result = await new TelemetryRepository(db).GetAggregateStatsAsync(vehicle.Id, now.AddDays(-1), now.AddDays(1), ct);

        Assert.Null(result.ClimateUsagePct);
        Assert.Equal(0, result.ClimateOnSnapshots);
        Assert.Equal(0, result.TotalClimateSnapshots);
    }

    [Fact]
    public async Task GetAggregateStats_MixedClimateSnapshots_ComputesCorrectPercentage()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000002" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var now = DateTime.UtcNow;
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now.AddMinutes(-1), ClimateOn = true },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now.AddMinutes(-2), ClimateOn = true },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now.AddMinutes(-3), ClimateOn = false },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now.AddMinutes(-4), ClimateOn = false }
        );
        await db.SaveChangesAsync(ct);

        var result = await new TelemetryRepository(db).GetAggregateStatsAsync(vehicle.Id, now.AddDays(-1), now.AddDays(1), ct);

        Assert.Equal(50, result.ClimateUsagePct);
        Assert.Equal(2, result.ClimateOnSnapshots);
        Assert.Equal(4, result.TotalClimateSnapshots);
    }

    [Fact]
    public async Task GetAggregateStats_OutsideDateRange_IsExcluded()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000003" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var now = DateTime.UtcNow;
        db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = now.AddDays(-30), ClimateOn = true });
        await db.SaveChangesAsync(ct);

        var result = await new TelemetryRepository(db).GetAggregateStatsAsync(vehicle.Id, now.AddDays(-1), now.AddDays(1), ct);

        Assert.Equal(0, result.TotalClimateSnapshots);
    }

    // ── Status readings ──────────────────────────────────────────────────────

    private static TelemetrySnapshot MakeStatusPoll(int vehicleId, DateTime arrivedAt, bool locked, DateTime? polledAt = null) =>
        new() { VehicleId = vehicleId, RecordedAt = arrivedAt, LastVehicleStateAt = polledAt ?? arrivedAt, IsLocked = locked };

    [Fact]
    public async Task GetStatusReadings_ReturnsTheNewestStatusPolls_NewestFirst()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var t0 = new DateTime(2026, 9, 23, 15, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            MakeStatusPoll(vehicle.Id, t0, locked: true),
            MakeStatusPoll(vehicle.Id, t0.AddMinutes(2.5), locked: true),
            // A row without a lock reading is not a status poll.
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(3), InteriorTemperature = 20 },
            MakeStatusPoll(vehicle.Id, t0.AddMinutes(5), locked: false));
        await db.SaveChangesAsync(ct);

        var readings = await new TelemetryRepository(db).GetStatusReadingsAsync(vehicle.Id, 2, ct);

        Assert.Equal([t0.AddMinutes(5), t0.AddMinutes(2.5)], readings.Select(r => r.ArrivedAt));
        Assert.False(readings[0].State.IsLocked);
    }

    // A reconnecting consumer is handed every retained message again, so the car's last poll
    // lands in a new row hours later. It is still that one poll, from when it first arrived.
    [Fact]
    public async Task GetStatusReadings_APollDeliveredAgain_ComesBackOnceAtItsFirstArrival()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        var polledAt = new DateTime(2026, 9, 23, 15, 7, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            MakeStatusPoll(vehicle.Id, polledAt, locked: false),
            MakeStatusPoll(vehicle.Id, polledAt.AddHours(6), locked: false, polledAt: polledAt));
        await db.SaveChangesAsync(ct);

        var readings = await new TelemetryRepository(db).GetStatusReadingsAsync(vehicle.Id, 5, ct);

        Assert.Equal(polledAt, Assert.Single(readings).ArrivedAt);
    }

    private static async Task<int> ChargePollsAsync(AppDbContext db, CancellationToken ct, params (DateTime At, string? Reason)[] polls)
    {
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        db.TelemetrySnapshots.AddRange(polls.Select(p => new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = p.At,
            IsCharging = false,
            ChargingStopReason = p.Reason,
        }));
        // A newer row from another poll, which says nothing about charging.
        db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = polls.Max(p => p.At).AddMinutes(1), IsLocked = true });
        await db.SaveChangesAsync(ct);
        return vehicle.Id;
    }

    [Fact]
    public async Task GetNewestChargingReport_ReadsTheNewestChargePoll()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var t0 = new DateTime(2026, 10, 11, 20, 0, 0, DateTimeKind.Utc);
        var vehicleId = await ChargePollsAsync(db, ct, (t0, null), (t0.AddMinutes(5), "CHARGER_PORT_OVER_TEMPERATURE"));

        var report = await new TelemetryRepository(db).GetNewestChargingReportAsync(vehicleId, ct);
        Assert.Equal(new ChargingReport(t0.AddMinutes(5), null, "CHARGER_PORT_OVER_TEMPERATURE"), report);
    }

    // The gateway never sends "no reason", so an old fault stays on record: a newer poll without
    // one means the car gives none now.
    [Fact]
    public async Task GetNewestChargingReport_OldFaultBehindANewerPoll_IsNotReturned()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var t0 = new DateTime(2026, 10, 1, 20, 0, 0, DateTimeKind.Utc);
        var vehicleId = await ChargePollsAsync(db, ct, (t0, "CHARGER_STATUS_ABNORMAL"), (t0.AddDays(10), null));

        var report = await new TelemetryRepository(db).GetNewestChargingReportAsync(vehicleId, ct);
        Assert.NotNull(report);
        Assert.Null(report.StopReason);
    }

    // ── Elevation ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(20, null)] // A warm day: the parked car's 0 was never measured.
    [InlineData(3, 0.0)]
    public async Task GetTemperatures_ChecksAParkedZeroAgainstTheReadingBeforeThePeriod(double before, double? expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddHours(-3), ExteriorTemperature = before, InteriorTemperature = 30 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(5), ExteriorTemperature = 0, InteriorTemperature = 18, EngineRunning = false },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(6), BatteryVoltage = 12.6 },
            new TelemetrySnapshot { VehicleId = vehicle.Id + 1, RecordedAt = t0.AddMinutes(7), ExteriorTemperature = 40, InteriorTemperature = 40 });
        await db.SaveChangesAsync(ct);

        // From within a step: its earlier readings belong to it too.
        var points = await new TelemetryRepository(db).GetTemperaturesAsync(vehicle.Id, t0.AddMinutes(20), t0.AddMinutes(40), ct);

        Assert.Equal([new TemperaturePoint(t0, 18, expected), new TemperaturePoint(t0.AddMinutes(30), null, null)], points);
    }

    [Fact]
    public async Task GetElevations_GivesTheTripsHeights_LeavingOutWhatNoRoadIsAt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(-5), Elevation = 3 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(4), Elevation = 18.5 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0, Elevation = 2.5 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(2), Elevation = -9999 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(3), BatteryVoltage = 12.6 },
            new TelemetrySnapshot { VehicleId = vehicle.Id + 1, RecordedAt = t0.AddMinutes(1), Elevation = 40 });
        await db.SaveChangesAsync(ct);

        var heights = await new TelemetryRepository(db).GetElevationsAsync(vehicle.Id, t0, t0.AddMinutes(10), ct);

        Assert.Equal([new ElevationReading(t0, 2.5), new ElevationReading(t0.AddMinutes(4), 18.5)], heights);
    }

    [Fact]
    public async Task GetElevations_ThinsALongTripOut_KeepingItsLastReading()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var count = ElevationReading.MaxReadings * 2 + 1;
        db.TelemetrySnapshots.AddRange(Enumerable.Range(0, count).Select(i =>
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddSeconds(i * 10), Elevation = i % 50 }));
        await db.SaveChangesAsync(ct);

        var heights = await new TelemetryRepository(db).GetElevationsAsync(vehicle.Id, t0, t0.AddDays(1), ct);

        Assert.True(heights.Count <= ElevationReading.MaxReadings + 1);
        Assert.Equal(t0, heights[0].RecordedAt);
        Assert.Equal(t0.AddSeconds((count - 1) * 10), heights[^1].RecordedAt);
    }
}

// ── MergeIntoAsync tests ─────────────────────────────────────────────────────

public class TelemetryRepositoryMergeTests
{
    private static async Task<(AppDbContext db, TelemetryRepository repo, Vehicle vehicle)> SetupAsync()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync();
        return (db, new TelemetryRepository(db), vehicle);
    }

    // The Worker merges every message in a scope of its own, so the row is never tracked yet.
    [Fact]
    public async Task MergeIntoAsync_FromAFreshContext_WritesThePatchAndKeepsTheRest()
    {
        var ct = TestContext.Current.CancellationToken;
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        long id;
        int vehicleId;
        var recordedAt = new DateTime(2026, 10, 19, 8, 0, 0, DateTimeKind.Utc);
        await using (var first = new AppDbContext(options))
        {
            var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
            first.Vehicles.Add(vehicle);
            await first.SaveChangesAsync(ct);
            vehicleId = vehicle.Id;
            id = await new TelemetryRepository(first).AddAsync(
                new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = recordedAt, FuelLevelPercent = 60, BatteryVoltage = 12.6 }, ct);
        }

        await using (var second = new AppDbContext(options))
        {
            await new TelemetryRepository(second).MergeIntoAsync(
                id, new TelemetrySnapshot { VehicleId = vehicleId, FuelLevelPercent = 55, EvSocPercent = 80 }, ct);
        }

        await using var check = new AppDbContext(options);
        var row = Assert.Single(await check.TelemetrySnapshots.ToListAsync(ct));
        Assert.Equal(55, row.FuelLevelPercent);
        Assert.Equal(80, row.EvSocPercent);
        Assert.Equal(12.6, row.BatteryVoltage);
        Assert.Equal(recordedAt, row.RecordedAt);
    }

    [Fact]
    public async Task MergeIntoAsync_FromAFreshContext_AddsThePatch_WhenTheRowIsGone()
    {
        var ct = TestContext.Current.CancellationToken;
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new AppDbContext(options);
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);

        await using (var merging = new AppDbContext(options))
            await new TelemetryRepository(merging).MergeIntoAsync(
                99999, new TelemetrySnapshot { VehicleId = vehicle.Id, FuelLevelPercent = 70 }, ct);

        var row = Assert.Single(await db.TelemetrySnapshots.AsNoTracking().ToListAsync(ct));
        Assert.Equal(70, row.FuelLevelPercent);
    }

    [Fact]
    public async Task AddAsync_ReturnsNewRowId()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, repo, vehicle) = await SetupAsync();

        var id = await repo.AddAsync(new TelemetrySnapshot { VehicleId = vehicle.Id, FuelLevelPercent = 60 }, ct);

        Assert.True(id > 0);
    }

    [Fact]
    public async Task MergeIntoAsync_MergesFieldsIntoExistingRow()
    {
        var ct = TestContext.Current.CancellationToken;
        var (db, repo, vehicle) = await SetupAsync();

        var id = await repo.AddAsync(new TelemetrySnapshot { VehicleId = vehicle.Id, FuelLevelPercent = 60 }, ct);
        await repo.MergeIntoAsync(id, new TelemetrySnapshot { VehicleId = vehicle.Id, EvSocPercent = 80 }, ct);

        var row = await db.TelemetrySnapshots.FindAsync([id], ct);
        Assert.Equal(60, row!.FuelLevelPercent);
        Assert.Equal(80, row.EvSocPercent);
    }

    [Fact]
    public async Task MergeIntoAsync_LastWriteWins_OverwritesExistingField()
    {
        var ct = TestContext.Current.CancellationToken;
        var (db, repo, vehicle) = await SetupAsync();

        var id = await repo.AddAsync(new TelemetrySnapshot { VehicleId = vehicle.Id, FuelLevelPercent = 60 }, ct);
        await repo.MergeIntoAsync(id, new TelemetrySnapshot { VehicleId = vehicle.Id, FuelLevelPercent = 55 }, ct);

        var row = await db.TelemetrySnapshots.FindAsync([id], ct);
        Assert.Equal(55, row!.FuelLevelPercent);
    }

    [Fact]
    public async Task MergeIntoAsync_NullFieldInPatch_LeavesExistingValueUnchanged()
    {
        var ct = TestContext.Current.CancellationToken;
        var (db, repo, vehicle) = await SetupAsync();

        var id = await repo.AddAsync(new TelemetrySnapshot { VehicleId = vehicle.Id, FuelLevelPercent = 60, EvSocPercent = 80 }, ct);
        await repo.MergeIntoAsync(id, new TelemetrySnapshot { VehicleId = vehicle.Id, BatteryVoltage = 12.8 }, ct);

        var row = await db.TelemetrySnapshots.FindAsync([id], ct);
        Assert.Equal(60, row!.FuelLevelPercent);
        Assert.Equal(80, row.EvSocPercent);
        Assert.Equal(12.8, row.BatteryVoltage);
    }

    [Fact]
    public async Task MergeIntoAsync_MissingRow_InsertsNewRow()
    {
        var ct = TestContext.Current.CancellationToken;
        var (db, repo, vehicle) = await SetupAsync();

        await repo.MergeIntoAsync(99999, new TelemetrySnapshot { VehicleId = vehicle.Id, FuelLevelPercent = 70 }, ct);

        Assert.Equal(1, await db.TelemetrySnapshots.CountAsync(ct));
    }

    // Parked, the car keeps sending rows without a position; the newest fix is still the answer.
    [Fact]
    public async Task GetLatestPositionAsync_IsTheNewestFix_PastRowsWithoutOne()
    {
        var ct = TestContext.Current.CancellationToken;
        var (db, repo, vehicle) = await SetupAsync();
        var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0, Latitude = 52.0, Longitude = 5.0, Heading = 90 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(5), Latitude = 52.1, Longitude = 5.1, Heading = 180 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(10), IsLocked = true },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = t0.AddMinutes(15), Latitude = 53.0 });
        await db.SaveChangesAsync(ct);

        Assert.Equal(new PositionFix(52.1, 5.1, 180), await repo.GetLatestPositionAsync(vehicle.Id, ct));
    }

    [Fact]
    public async Task GetLatestPositionAsync_NoFixEver_IsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        var (db, repo, vehicle) = await SetupAsync();
        db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = DateTime.UtcNow, IsLocked = true });
        await db.SaveChangesAsync(ct);

        Assert.Null(await repo.GetLatestPositionAsync(vehicle.Id, ct));
    }
}
