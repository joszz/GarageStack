using System.Text.Json;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

public class TripRecorderTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    private sealed class Setup : IAsyncDisposable
    {
        public AppDbContext Db { get; } = new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

        public Vehicle Vehicle { get; } = new() { Vin = "FAKEVN00000000001" };
        public TripRepository Trips { get; }
        public TripRecorder Recorder { get; }

        public Setup()
        {
            var telemetry = new TelemetryRepository(Db);
            Trips = new TripRepository(Db, telemetry);
            Recorder = new TripRecorder(telemetry, Trips, NullLogger.Instance);
            Db.Vehicles.Add(Vehicle);
            Db.SaveChanges();
        }

        public async Task AddFixesAsync(IEnumerable<(DateTime At, double Lat, double? Speed)> fixes, CancellationToken ct)
        {
            Db.TelemetrySnapshots.AddRange(fixes.Select(f => new TelemetrySnapshot
            {
                VehicleId = Vehicle.Id,
                RecordedAt = f.At,
                Latitude = f.Lat,
                Longitude = 0.0,
                Speed = f.Speed,
            }));
            await Db.SaveChangesAsync(ct);
        }

        public async Task AddOdometerAsync(DateTime at, double km, CancellationToken ct)
        {
            Db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = Vehicle.Id, RecordedAt = at, OdometerKm = km });
            await Db.SaveChangesAsync(ct);
        }

        public async Task AddCounterAsync(DateTime at, double counter, CancellationToken ct)
        {
            Db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = Vehicle.Id, RecordedAt = at, PowerUsageOfDay = counter });
            await Db.SaveChangesAsync(ct);
        }

        public async Task AddBatteryAsync(DateTime at, double soc, double kwh, double capacity, CancellationToken ct)
        {
            Db.TelemetrySnapshots.Add(new TelemetrySnapshot
            {
                VehicleId = Vehicle.Id,
                RecordedAt = at,
                EvSocPercent = soc,
                HvSocKwh = kwh,
                HvTotalCapacityKwh = capacity,
            });
            await Db.SaveChangesAsync(ct);
        }

        public Task<List<Trip>> SavedAsync(CancellationToken ct) =>
            Db.Trips.AsNoTracking().OrderBy(t => t.StartedAt).ToListAsync(ct);

        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    // A drive north from `start`, one fix every five minutes, then parked.
    private static (DateTime, double, double?)[] Drive(DateTime start) =>
    [
        (start, 51.50, 50),
        (start.AddMinutes(5), 51.55, 50),
        (start.AddMinutes(10), 51.60, 50),
        (start.AddMinutes(11), 51.60, 0),
    ];

    [Fact]
    public async Task SavedTrip_CarriesTheOdometerFromBeforeItLeftToAfterItParked()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        await s.AddFixesAsync(Drive(T0), ct);
        await s.AddOdometerAsync(T0.AddDays(-1), 24000.0, ct);   // stale, superseded
        await s.AddOdometerAsync(T0.AddMinutes(-2), 24010.0, ct); // parked before leaving
        await s.AddOdometerAsync(T0.AddMinutes(5), 24015.0, ct);  // mid-drive
        await s.AddOdometerAsync(T0.AddMinutes(12), 24021.4, ct); // reported after parking
        await s.AddOdometerAsync(T0.AddHours(3), 24050.0, ct);    // the next trip's, too late to count

        await s.Recorder.RecordAsync(s.Vehicle.Id, T0.AddHours(4), ct);

        var trip = Assert.Single(await s.SavedAsync(ct));
        Assert.Equal(24010.0, trip.OdometerStartKm);
        Assert.Equal(24021.4, trip.OdometerEndKm);
        Assert.Equal((51.50, 51.60), (trip.StartLatitude, trip.EndLatitude));
    }

    [Fact]
    public async Task SavedTrip_CarriesTheDayCountersRiseUntilItParked()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        await s.AddFixesAsync(Drive(T0), ct);
        await s.AddCounterAsync(T0.AddHours(-3), 300, ct);      // the morning's trip
        await s.AddCounterAsync(T0.AddMinutes(-2), 412, ct);    // parked before leaving
        await s.AddCounterAsync(T0.AddMinutes(5), 470, ct);     // mid-drive
        await s.AddCounterAsync(T0.AddMinutes(12), 597, ct);    // reported after parking
        await s.AddCounterAsync(T0.AddHours(3), 800, ct);       // the next trip's, too late to count

        await s.Recorder.RecordAsync(s.Vehicle.Id, T0.AddHours(4), ct);

        var trip = Assert.Single(await s.SavedAsync(ct));
        Assert.Equal(185, trip.CounterUsed);
        Assert.Equal(3, trip.CounterReadings);
    }

    [Fact]
    public async Task SavedTrip_CarriesBatteryReadingsAtDepartureAndAfterParking()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        await s.AddFixesAsync(Drive(T0), ct);
        await s.AddBatteryAsync(T0.AddMinutes(-2), 80, 48, 60, ct);
        await s.AddBatteryAsync(T0.AddMinutes(6), 72, 43.2, 60, ct);
        await s.AddBatteryAsync(T0.AddMinutes(15), 68, 40.8, 60, ct);
        await s.AddBatteryAsync(T0.AddHours(3), 90, 54, 60, ct);

        await s.Recorder.RecordAsync(s.Vehicle.Id, T0.AddHours(4), ct);

        var trip = Assert.Single(await s.SavedAsync(ct));
        Assert.Equal(80, trip.BatteryStartSocPercent);
        Assert.Equal(68, trip.BatteryEndSocPercent);
        Assert.Equal(48, trip.BatteryStartHvSocKwh);
        Assert.Equal(40.8, trip.BatteryEndHvSocKwh);
        Assert.Equal(60, trip.BatteryStartHvTotalCapacityKwh);
        Assert.Equal(60, trip.BatteryEndHvTotalCapacityKwh);
    }

    [Fact]
    public async Task SavedTrip_WithoutACounter_IsMarkedAsLookedAt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        await s.AddFixesAsync(Drive(T0), ct);

        await s.Recorder.RecordAsync(s.Vehicle.Id, T0.AddHours(1), ct);

        var trip = Assert.Single(await s.SavedAsync(ct));
        Assert.Null(trip.CounterUsed);
        Assert.Equal(0, trip.CounterReadings);
    }

    [Fact]
    public async Task SavedTrip_WithoutAnyOdometerReport_HasNone()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        await s.AddFixesAsync(Drive(T0), ct);

        await s.Recorder.RecordAsync(s.Vehicle.Id, T0.AddHours(1), ct);

        var trip = Assert.Single(await s.SavedAsync(ct));
        Assert.Null(trip.OdometerStartKm);
        Assert.Null(trip.OdometerEndKm);
    }

    [Fact]
    public async Task NoFixes_SavesNothingAndSetsNoLine()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();

        Assert.Equal(0, await s.Recorder.RecordAsync(s.Vehicle.Id, T0, ct));
        Assert.Null(await s.Trips.GetRecordedUntilAsync(s.Vehicle.Id, ct));
    }

    [Fact]
    public async Task FirstRun_SavesTheWholeHistoryAWeekAtATime()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        await s.AddFixesAsync([.. Drive(T0), .. Drive(T0.AddDays(10)), .. Drive(T0.AddDays(20))], ct);
        var now = T0.AddDays(30);

        Assert.Equal(3, await s.Recorder.RecordAsync(s.Vehicle.Id, now, ct));

        Assert.Equal([T0, T0.AddDays(10), T0.AddDays(20)], (await s.SavedAsync(ct)).Select(t => t.StartedAt));
        Assert.Equal(now - TripRecorder.SettleTime, await s.Trips.GetRecordedUntilAsync(s.Vehicle.Id, ct));
    }

    [Fact]
    public async Task TripAcrossAWeekBoundary_IsSavedOnceAndWhole()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        // The first week of history ends between the second drive's first and last fix.
        var crossing = T0 + TripRecorder.Chunk - TimeSpan.FromMinutes(7);
        await s.AddFixesAsync([.. Drive(T0), .. Drive(crossing)], ct);

        Assert.Equal(2, await s.Recorder.RecordAsync(s.Vehicle.Id, T0.AddDays(10), ct));

        var saved = await s.SavedAsync(ct);
        Assert.Equal(2, saved.Count);
        Assert.Equal(crossing, saved[1].StartedAt);
        Assert.Equal(3, saved[1].PointCount);
    }

    [Fact]
    public async Task TripBeingDriven_IsSavedOnlyOnceItHasEnded()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        await s.AddFixesAsync([.. Drive(T0).Take(3)], ct);

        Assert.Equal(0, await s.Recorder.RecordAsync(s.Vehicle.Id, T0.AddMinutes(12), ct));
        Assert.Empty(await s.SavedAsync(ct));

        await s.AddFixesAsync([.. Drive(T0).Skip(3)], ct);

        // Parked at minute 11, which is final five minutes later, once that fix has settled.
        Assert.Equal(0, await s.Recorder.RecordAsync(s.Vehicle.Id, T0.AddMinutes(16), ct));
        Assert.Equal(1, await s.Recorder.RecordAsync(s.Vehicle.Id, T0.AddMinutes(17), ct));
        Assert.Equal(3, Assert.Single(await s.SavedAsync(ct)).PointCount);
    }

    [Fact]
    public async Task UnfinishedTrip_HoldsTheLineAtItsStart()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        var second = T0.AddHours(2);
        await s.AddFixesAsync([.. Drive(T0), .. Drive(second).Take(2)], ct);

        Assert.Equal(1, await s.Recorder.RecordAsync(s.Vehicle.Id, second.AddMinutes(6), ct));

        Assert.Equal(second, await s.Trips.GetRecordedUntilAsync(s.Vehicle.Id, ct));
    }

    [Fact]
    public async Task RunningAgain_SavesNothingTwice()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        await s.AddFixesAsync(Drive(T0), ct);

        await s.Recorder.RecordAsync(s.Vehicle.Id, T0.AddHours(1), ct);
        Assert.Equal(0, await s.Recorder.RecordAsync(s.Vehicle.Id, T0.AddHours(2), ct));

        Assert.Single(await s.SavedAsync(ct));
    }

    [Fact]
    public async Task SegmentThatNeverEnds_IsCutAtTheWeekInsteadOfStallingTheLine()
    {
        // A fix every ten minutes, always moving, for eight days: never parked, never quiet.
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        var fixes = Enumerable.Range(0, 8 * 24 * 6)
            .Select(i => (T0.AddMinutes(10 * i), 51.0 + i * 0.001, (double?)20))
            .ToArray();
        await s.AddFixesAsync(fixes, ct);

        Assert.Equal(1, await s.Recorder.RecordAsync(s.Vehicle.Id, T0.AddDays(8), ct));

        Assert.Equal(T0 + TripRecorder.Chunk, await s.Trips.GetRecordedUntilAsync(s.Vehicle.Id, ct));
    }

    // ── Starting a trip where the car was parked ─────────────────────────────

    // The next morning's drive, whose first fix lands about 5.6 km north of where Drive parked.
    private static (DateTime, double, double?)[] MorningDrive(DateTime first) =>
    [
        (first, 51.65, 50),
        (first.AddMinutes(5), 51.70, 50),
        (first.AddMinutes(10), 51.75, 50),
        (first.AddMinutes(11), 51.75, 0),
    ];

    [Fact]
    public async Task TripAfterTheCarSlept_StartsWhereItParkedWhenTheOdometerAgrees()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        var morning = T0.AddHours(20);
        await s.AddFixesAsync([.. Drive(T0), .. MorningDrive(morning)], ct);
        await s.AddOdometerAsync(T0.AddMinutes(12), 24021.0, ct);
        await s.AddOdometerAsync(morning, 24027.0, ct);

        await s.Recorder.RecordAsync(s.Vehicle.Id, morning.AddHours(1), ct);

        var trip = (await s.SavedAsync(ct))[1];
        var points = JsonSerializer.Deserialize<List<TripPoint>>(trip.PointsJson)!;
        Assert.Equal((51.60, 0.0, TripPointSource.Anchored), (points[0].Latitude, points[0].Speed, points[0].Source));
        Assert.Equal(points[0].RecordedAt, trip.StartedAt);
        // No wake-up was reported, so it left the 5.6 km at town speed before the first fix.
        Assert.InRange(trip.StartedAt, morning.AddMinutes(-13.5), morning.AddMinutes(-13.2));
        Assert.Equal((51.60, 4, 16.68), (trip.StartLatitude, trip.PointCount, trip.DistanceKm));
        Assert.Equal(24021.0, trip.OdometerStartKm);
        Assert.Null(points[1].Source);
    }

    [Fact]
    public async Task TripAfterTheCarSlept_LeavesWhenTheCarWokeUp()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        var morning = T0.AddHours(20);
        await s.AddFixesAsync([.. Drive(T0), .. MorningDrive(morning)], ct);
        await s.AddOdometerAsync(T0.AddMinutes(12), 24021.0, ct);
        await s.AddOdometerAsync(morning, 24027.0, ct);
        // The car woke up, without a fix, eight minutes before its first one.
        s.Db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = s.Vehicle.Id, RecordedAt = morning.AddMinutes(-8), BatteryVoltage = 12.6 });
        await s.Db.SaveChangesAsync(ct);

        await s.Recorder.RecordAsync(s.Vehicle.Id, morning.AddHours(1), ct);

        Assert.Equal(morning.AddMinutes(-8), (await s.SavedAsync(ct))[1].StartedAt);
    }

    [Fact]
    public async Task TripAfterTheCarSlept_StaysAsRecordedWhenTheOdometerDidNotMove()
    {
        // 5.6 km without a kilometre on the clock: a ferry, a tow truck or a GPS jump.
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        var morning = T0.AddHours(20);
        await s.AddFixesAsync([.. Drive(T0), .. MorningDrive(morning)], ct);
        await s.AddOdometerAsync(T0.AddMinutes(12), 24021.0, ct);
        await s.AddOdometerAsync(morning, 24021.0, ct);

        await s.Recorder.RecordAsync(s.Vehicle.Id, morning.AddHours(1), ct);

        var trip = (await s.SavedAsync(ct))[1];
        Assert.Equal((morning, 51.65, 3), (trip.StartedAt, trip.StartLatitude, trip.PointCount));
    }

    [Fact]
    public async Task FirstTripOfAWeek_StartsWhereTheCarParkedTheWeekBefore()
    {
        // The recorder reads a week at a time, so the parked fix is not among the fixes it cuts.
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        var later = T0 + TripRecorder.Chunk + TimeSpan.FromDays(1);
        await s.AddFixesAsync([.. Drive(T0), .. MorningDrive(later)], ct);
        await s.AddOdometerAsync(T0.AddMinutes(12), 24021.0, ct);
        await s.AddOdometerAsync(later, 24027.0, ct);

        Assert.Equal(2, await s.Recorder.RecordAsync(s.Vehicle.Id, later.AddHours(1), ct));

        var trip = (await s.SavedAsync(ct))[1];
        Assert.Equal((51.60, 4), (trip.StartLatitude, trip.PointCount));
        Assert.True(trip.StartedAt < later);
    }

    // ── Drives no poll caught (issue #640) ───────────────────────────────────

    [Fact]
    public async Task UnseenDrive_IsSavedAsAStraightLineWithTheOdometersDistance()
    {
        // Drive parks at 51.60; the gateway slept through the drive back and next saw the car
        // parked 22 km north, 25 km further on the clock.
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        var seen = T0.AddHours(20);
        await s.AddFixesAsync([.. Drive(T0), (seen, 51.80, 0), (seen.AddMinutes(2), 51.80, 0)], ct);
        await s.AddOdometerAsync(T0.AddMinutes(12), 24021.0, ct);
        await s.AddOdometerAsync(seen, 24046.0, ct);

        Assert.Equal(2, await s.Recorder.RecordAsync(s.Vehicle.Id, seen.AddHours(1), ct));

        var trip = (await s.SavedAsync(ct))[1];
        var points = JsonSerializer.Deserialize<List<TripPoint>>(trip.PointsJson)!;
        Assert.All(points, p => Assert.Equal(TripPointSource.Anchored, p.Source));
        Assert.Equal((51.60, 51.80, 2, 25.0), (trip.StartLatitude, trip.EndLatitude, trip.PointCount, trip.DistanceKm));
        Assert.Equal(seen, trip.EndedAt);
        // Nothing says when it left, so it drove the 25 km at 50 km/h before it was seen.
        Assert.Equal(seen.AddMinutes(-30), trip.StartedAt);
        Assert.Equal((24021.0, 24046.0), (trip.OdometerStartKm, trip.OdometerEndKm));
        Assert.Null(trip.MaxSpeedKmh);
    }

    [Fact]
    public async Task UnseenDrive_IsNotSavedWhenTheOdometerStoodStill()
    {
        // 22 km without a kilometre on the clock: a ferry, a tow truck or a GPS jump.
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        var seen = T0.AddHours(20);
        await s.AddFixesAsync([.. Drive(T0), (seen, 51.80, 0)], ct);
        await s.AddOdometerAsync(T0.AddMinutes(12), 24021.0, ct);
        await s.AddOdometerAsync(seen, 24021.0, ct);

        Assert.Equal(1, await s.Recorder.RecordAsync(s.Vehicle.Id, seen.AddHours(1), ct));
    }

    [Fact]
    public async Task UnseenDrive_FromWhereTheCarStoodTheWeekBefore()
    {
        // The daily poll on the spot falls in the first week, the car is next seen in the second.
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        var seen = T0 + TripRecorder.Chunk + TimeSpan.FromHours(6);
        await s.AddFixesAsync([.. Drive(T0), (T0 + TripRecorder.Chunk - TimeSpan.FromHours(12), 51.60, 0), (seen, 51.80, 0)], ct);
        await s.AddOdometerAsync(T0.AddMinutes(12), 24021.0, ct);
        await s.AddOdometerAsync(seen, 24046.0, ct);

        Assert.Equal(2, await s.Recorder.RecordAsync(s.Vehicle.Id, seen.AddHours(1), ct));

        var trip = (await s.SavedAsync(ct))[1];
        Assert.Equal((51.60, 51.80), (trip.StartLatitude, trip.EndLatitude));
        // Saved once: the next run does not cut it again.
        Assert.Equal(0, await s.Recorder.RecordAsync(s.Vehicle.Id, seen.AddHours(2), ct));
    }

    // A fix without a speed counts as standing still only near the fix before it, at the end of a
    // week too: the trips saved do not depend on where the week happens to end.
    [Fact]
    public async Task UnseenDrive_NotFromAFixThatMovedJustBeforeTheWeekEnded()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = new Setup();
        var lastWeek = T0 + TripRecorder.Chunk - TimeSpan.FromHours(12);
        var seen = T0 + TripRecorder.Chunk + TimeSpan.FromHours(6);
        await s.AddFixesAsync([(T0, 51.50, 50), (T0.AddMinutes(5), 51.55, 50), (lastWeek, 51.60, null), (seen, 51.80, 0)], ct);
        await s.AddOdometerAsync(lastWeek, 24021.0, ct);
        await s.AddOdometerAsync(seen, 24046.0, ct);

        Assert.Equal(1, await s.Recorder.RecordAsync(s.Vehicle.Id, seen.AddHours(1), ct));
    }
}
