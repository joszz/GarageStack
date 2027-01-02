using GarageStack.Api.Mcp;
using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Data.Services;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;

namespace GarageStack.Tests;

/// <summary>What the MCP tools answer about charging, upkeep, places and climate schedules, for one car.</summary>
public sealed class McpCarDataToolsTests : IAsyncDisposable
{
    // Saturday 12 December 2026, 13:00 in Amsterdam.
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
    private static readonly (double Latitude, double Longitude) Home = (52.3676, 4.9041);
    private static readonly (double Latitude, double Longitude) Gym = (52.0907, 5.1215);
    private const string Amsterdam = "Europe/Amsterdam";

    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Vehicle _car = new() { Id = 1, Vin = "FAKEVN00000000001", ConfigJson = """{"hw_version":"EV"}""" };
    private readonly FixedTimeProvider _clock = new(new DateTimeOffset(Now));
    private readonly ITelemetryRepository _telemetry;
    private readonly McpContext _context;

    public McpCarDataToolsTests()
    {
        _telemetry = new TelemetryRepository(_db);
        _context = new McpContext(new VehicleRepository(_db), VehicleDefaults.Default, _clock);
        _db.Vehicles.Add(_car);
        _db.SaveChanges();
    }

    public ValueTask DisposeAsync() => _db.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task SaveAsync(params object[] rows)
    {
        _db.AddRange(rows);
        await _db.SaveChangesAsync(Ct);
    }

    // ── get_charge_sessions ──

    private static TelemetrySnapshot Reading(DateTime at, bool? charging = null, double? soc = null) => new()
    {
        VehicleId = 1,
        RecordedAt = at,
        IsCharging = charging,
        EvSocPercent = soc,
        Latitude = Home.Latitude,
        Longitude = Home.Longitude,
    };

    [Fact]
    public async Task ChargeSessions_AreListedNewestFirst_InTheZoneAskedFor()
    {
        var first = Now.AddDays(-3);
        var second = Now.AddDays(-1);
        await SaveAsync(
            Reading(first, true, 40), Reading(first.AddHours(2), false, 80),
            Reading(second, true, 50), Reading(second.AddMinutes(90), false, 70));

        var answer = await new ChargingTools(_context, _telemetry).GetChargeSessions(timeZone: Amsterdam, ct: Ct);

        Assert.Equal(2, answer.SessionCount);
        Assert.Null(answer.Note);
        Assert.Equal((new DateOnly(2026, 11, 13), new DateOnly(2026, 12, 12)), (answer.From, answer.To));
        var newest = answer.Sessions[0];
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 13, 0, 0, TimeSpan.FromHours(1)), newest.StartedAt);
        Assert.Equal((90, 50, 70), (newest.DurationMinutes, newest.StartPercent, newest.EndPercent));
        Assert.Equal((Home.Latitude, Home.Longitude), (newest.Latitude, newest.Longitude));
    }

    // Rather than an empty list, which a model would read as a car that never charged.
    [Fact]
    public async Task ChargeSessions_OfAPlainHybrid_SayWhyThereAreNone()
    {
        _car.ConfigJson = """{"hw_version":"HEV"}""";
        await SaveAsync();

        var answer = await new ChargingTools(_context, _telemetry).GetChargeSessions(ct: Ct);

        Assert.Empty(answer.Sessions);
        Assert.Contains("hybrid", answer.Note);
    }

    // ── get_maintenance and get_registration ──

    private MaintenanceTools Maintenance(bool rdw) => new(
        _context, new MaintenanceRepository(_db), new ReminderRepository(_db), _telemetry,
        new RdwLookups(new RdwRepository(_db), new RdwOptions { Enabled = rdw }), new RdwOptions { Enabled = rdw });

    [Fact]
    public async Task Maintenance_HasTheItemsWithTheirState_TheCosts_AndTheReminders()
    {
        await SaveAsync(
            new TelemetrySnapshot { VehicleId = 1, RecordedAt = Now.AddHours(-1), OdometerKm = 31000.4 },
            new MaintenanceItem
            {
                VehicleId = 1,
                Name = "Service",
                IntervalKm = 15000,
                LastServiceOdometerKm = 15000,
                LogEntries = [new MaintenanceLogEntry { PerformedAt = Now.AddYears(-1), OdometerKm = 15000, Cost = 249.50m }],
            },
            new Reminder { VehicleId = 1, Name = "Insurance", DueOn = new DateOnly(2027, 2, 1) });

        var answer = await Maintenance(rdw: false).GetMaintenance(ct: Ct);

        Assert.Equal(31000, answer.OdometerKm);
        var item = Assert.Single(answer.Items);
        Assert.Equal(("Service", "overdue"), (item.Name, item.DueStatus));
        Assert.Equal(249.50m, Assert.Single(answer.Costs).Cost);
        Assert.Equal("Insurance", Assert.Single(answer.Reminders).Name);
    }

    [Fact]
    public async Task Registration_SaysWhenLookupsAreOff_AndWhatIsKnownWhenTheyAreOn()
    {
        var refused = await Assert.ThrowsAsync<McpException>(() => Maintenance(rdw: false).GetRegistration(ct: Ct));
        Assert.Contains("RDW_ENABLED", refused.Message);

        Assert.NotNull(await Maintenance(rdw: true).GetRegistration(ct: Ct));
    }

    // ── get_visited_places and get_place_visits ──

    private PlaceTools Places() => new(_context, new TripRepository(_db, _telemetry, clock: _clock), new CommutePlaceRepository(_db));

    private static Trip Drive(
        long id, DateTime start, (double Latitude, double Longitude) from, (double Latitude, double Longitude) to) => new()
        {
            Id = id,
            VehicleId = 1,
            StartedAt = start,
            EndedAt = start.AddMinutes(30),
            DistanceKm = 42.04,
            PointCount = 2,
            StartLatitude = from.Latitude,
            StartLongitude = from.Longitude,
            EndLatitude = to.Latitude,
            EndLongitude = to.Longitude,
        };

    // To the gym on two evenings, an hour and a half each, and home again.
    private Task DriveToTheGymAsync() => SaveAsync(
        new CommutePlace { VehicleId = 1, Kind = CommutePlaceKind.Home, Latitude = Home.Latitude, Longitude = Home.Longitude },
        Drive(1, Now.AddDays(-8), Home, Gym), Drive(2, Now.AddDays(-8).AddHours(2), Gym, Home),
        Drive(3, Now.AddDays(-1), Home, Gym), Drive(4, Now.AddDays(-1).AddHours(2), Gym, Home),
        // Somewhere the car was before the period asked for.
        Drive(5, Now.AddYears(-3), Home, (53.2, 6.5)));

    [Fact]
    public async Task VisitedPlaces_AreNamedWhenSaved_WithTheirVisitsAndUsualStay()
    {
        await DriveToTheGymAsync();

        var answer = await Places().GetVisitedPlaces(timeZone: Amsterdam, ct: Ct);

        Assert.Equal((2, false), (answer.PlaceCount, answer.Truncated));
        var home = Assert.Single(answer.Places, p => p.Kind == "home");
        Assert.Equal((2, 4), (home.Visits, home.LatestTripId));
        var gym = Assert.Single(answer.Places, p => p.Kind is null);
        Assert.Equal((2, 90, 3), (gym.Visits, gym.TypicalStayMinutes, gym.LatestTripId));
        Assert.Equal((Gym.Latitude, Gym.Longitude), (gym.Latitude, gym.Longitude));
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 13, 30, 0, TimeSpan.FromHours(1)), gym.LastVisitAt);
    }

    [Fact]
    public async Task VisitsToAPlace_AreListedNewestFirst()
    {
        await DriveToTheGymAsync();

        var answer = await Places().GetPlaceVisits(3, timeZone: Amsterdam, ct: Ct);

        Assert.Equal((2, false), (answer.VisitCount, answer.Truncated));
        Assert.Equal(
            [
                new McpPlaceVisit(3, new DateTimeOffset(2026, 12, 11, 13, 30, 0, TimeSpan.FromHours(1)), 90, 42),
                new McpPlaceVisit(1, new DateTimeOffset(2026, 12, 4, 13, 30, 0, TimeSpan.FromHours(1)), 90, 42),
            ],
            answer.Visits);
    }

    // The last stay of the period is known from the trip after it, though that trip is outside it.
    [Fact]
    public async Task APeriod_CountsOnlyTheVisitsInIt_ButKnowsHowLongTheLastWas()
    {
        await DriveToTheGymAsync();
        await SaveAsync(Drive(6, Now.AddDays(-4), Home, Gym), Drive(7, Now.AddDays(-2), Gym, Home));

        var answer = await Places().GetPlaceVisits(6, from: "2026-12-07", to: "2026-12-08", timeZone: Amsterdam, ct: Ct);

        Assert.Equal(2 * 24 * 60 - 30, Assert.Single(answer.Visits).StayMinutes);
    }

    [Fact]
    public async Task ATripOutsideThePeriod_PointsBackToTheListOfPlaces()
    {
        await DriveToTheGymAsync();

        var refused = await Assert.ThrowsAsync<McpException>(() => Places().GetPlaceVisits(5, ct: Ct));

        Assert.Contains("get_visited_places", refused.Message);
    }

    [Fact]
    public async Task MorePlacesThanAnAnswerHolds_AreCut_AndCounted()
    {
        // Each about 11 km north of the one before.
        await SaveAsync([.. Enumerable.Range(0, PlaceTools.MaxRows + 5)
            .Select(i => Drive(i + 1, Now.AddDays(-200).AddDays(i), Home, (40 + i * 0.1, 5)))]);

        var answer = await Places().GetVisitedPlaces(ct: Ct);

        Assert.Equal((PlaceTools.MaxRows + 5, true, PlaceTools.MaxRows), (answer.PlaceCount, answer.Truncated, answer.Places.Count));
    }

    // ── get_climate_schedules ──

    private ClimateScheduleTools Schedules() => new(_context, new ClimateScheduleRepository(_db), new CommutePlaceRepository(_db));

    [Fact]
    public async Task ASchedule_IsToldInWords_WithItsTimesOnItsOwnClock()
    {
        await SaveAsync(new ClimateSchedule
        {
            VehicleId = 1,
            Name = "Work",
            StartTime = new TimeOnly(7, 30),
            Days = ClimateScheduleDays.Monday | ClimateScheduleDays.Sunday,
            TimeZoneId = Amsterdam,
            TemperatureC = 21,
            SeatLeftLevel = 2,
            DurationMinutes = 30,
            OnlyBelowC = 5,
            NextRunUtc = new DateTime(2026, 12, 14, 6, 30, 0, DateTimeKind.Utc),
            SkippedRunUtc = new DateTime(2026, 12, 13, 6, 30, 0, DateTimeKind.Utc),
            LastRunAt = new DateTime(2026, 12, 7, 6, 30, 0, DateTimeKind.Utc),
            LastRunOutcome = ClimateScheduleOutcome.SkippedTemperature,
        });

        var schedule = Assert.Single((await Schedules().GetClimateSchedules(ct: Ct)).Schedules);

        Assert.Equal(["monday", "sunday"], schedule.Days);
        Assert.Equal(("07:30", "climate", 21, 30, 5.0), (schedule.StartTime, schedule.Mode, schedule.TemperatureC, schedule.DurationMinutes, schedule.OnlyBelowC));
        Assert.Equal((2, null, null), (schedule.SeatLeftLevel, schedule.SeatRightLevel, schedule.RearDefroster));
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 7, 30, 0, TimeSpan.FromHours(1)), schedule.NextRun);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 7, 30, 0, TimeSpan.FromHours(1)), schedule.SkippedRun);
        Assert.Equal("skippedTemperature", schedule.LastRunOutcome);
    }

    [Fact]
    public async Task AScheduleBeforeDeparture_NamesThePlace_AndNoStartTime()
    {
        var home = new CommutePlace { VehicleId = 1, Kind = CommutePlaceKind.Home, Latitude = Home.Latitude, Longitude = Home.Longitude };
        await SaveAsync(home, new ClimateSchedule
        {
            VehicleId = 1,
            StartTime = new TimeOnly(7, 30),
            Days = ClimateScheduleDays.Monday,
            TimeZoneId = Amsterdam,
            Mode = ClimateScheduleMode.FrontDefrost,
            RearDefroster = true,
            DepartureLeadMinutes = 15,
            Place = home,
            // Passed already, so it means nothing any more.
            SkippedRunUtc = Now.AddDays(-5),
        });

        var schedule = Assert.Single((await Schedules().GetClimateSchedules(ct: Ct)).Schedules);

        Assert.Equal((null, 15, "home"), (schedule.StartTime, schedule.MinutesBeforeDeparture, schedule.DepartureFrom));
        Assert.Equal(("frontDefrost", null, true), (schedule.Mode, schedule.TemperatureC, schedule.RearDefroster));
        Assert.Null(schedule.SkippedRun);
        Assert.Null(schedule.NextRun);
    }
}
