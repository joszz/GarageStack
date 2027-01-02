using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Data.Services;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>
/// A Worker with its database in memory and a fake line to the car: what climate schedules need to
/// run in a test. Every scope shares one database.
/// </summary>
internal sealed class ClimateScheduleTestWorker : IDisposable
{
    public static readonly DateTimeOffset Now = new(2026, 10, 9, 5, 30, 0, TimeSpan.Zero);

    private readonly ServiceProvider _services;

    public FixedTimeProvider Clock { get; } = new(Now);
    public FakeCommandClient Car { get; } = new();
    public FakePushSender Push { get; } = new();
    public FakeWeatherClient Weather { get; } = new();
    public FakeDepartureSource Departures { get; } = new();
    public IServiceScopeFactory Scopes { get; }
    public ClimateScheduleRunner Runner { get; }
    public ClimateScheduleAnnouncer Announcer { get; }

    public ClimateScheduleTestWorker()
    {
        var root = new InMemoryDatabaseRoot();
        var name = Guid.NewGuid().ToString();
        _services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(name, root))
            // On the fixture's clock: the merged status only reads the last week, which a fixed date
            // would otherwise fall out of a week after it was written.
            .AddScoped<ITelemetryRepository>(sp => new TelemetryRepository(sp.GetRequiredService<AppDbContext>(), time: Clock))
            .AddScoped<IClimateScheduleRepository, ClimateScheduleRepository>()
            .AddScoped<IClimateRunRepository, ClimateRunRepository>()
            .AddScoped<ICommutePlaceRepository, CommutePlaceRepository>()
            .AddSingleton<IDepartureSource>(Departures)
            .AddScoped<DepartureLookup>()
            .BuildServiceProvider();
        Scopes = _services.GetRequiredService<IServiceScopeFactory>();
        var conditions = new ClimateScheduleConditionReader(Scopes, Weather, Clock);
        Announcer = new ClimateScheduleAnnouncer(
            conditions, Push, WorkerLocalizer.Notifications(), Clock, NullLogger<ClimateScheduleAnnouncer>.Instance);
        Runner = new ClimateScheduleRunner(
            Scopes, conditions, Car, Push, WorkerLocalizer.Notifications(), Clock, NullLogger<ClimateScheduleRunner>.Instance)
        {
            BusyRetryDelay = TimeSpan.Zero,
            InstructionFailedRetryDelay = TimeSpan.Zero,
        };
    }

    public ClimateScheduleService Service() =>
        new(NullLogger<ClimateScheduleService>.Instance, Scopes, Runner, Announcer, Clock);

    // The one car every schedule and reading belongs to, added on first use.
    private static async Task<Vehicle> VehicleAsync(AppDbContext db, string? saicUser = "user")
    {
        var vehicle = await db.Vehicles.FirstOrDefaultAsync(TestContext.Current.CancellationToken);
        if (vehicle is not null) return vehicle;

        vehicle = new Vehicle { Vin = "FAKEVN00000000001", SaicUser = saicUser };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return vehicle;
    }

    public async Task<ClimateSchedule> AddScheduleAsync(Action<ClimateSchedule>? configure = null, string? saicUser = "user")
    {
        using var scope = Scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var vehicle = await VehicleAsync(db, saicUser);

        var schedule = new ClimateSchedule
        {
            Vehicle = vehicle,
            StartTime = new TimeOnly(7, 30),
            Days = ClimateScheduleDays.Friday,
            TimeZoneId = "Europe/Amsterdam",
            Mode = ClimateScheduleMode.On,
            TemperatureC = 21,
            NextRunUtc = Now.UtcDateTime,
        };
        configure?.Invoke(schedule);
        db.ClimateSchedules.Add(schedule);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return schedule;
    }

    /// <summary>Saves the car's home, 250 m across, at <paramref name="latitude"/>, <paramref name="longitude"/>.</summary>
    public async Task<CommutePlace> AddHomeAsync(double latitude = 52.37, double longitude = 4.89)
    {
        using var scope = Scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var vehicle = await VehicleAsync(db);
        var home = new CommutePlace { VehicleId = vehicle.Id, Kind = CommutePlaceKind.Home, Latitude = latitude, Longitude = longitude };
        db.CommutePlaces.Add(home);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return home;
    }

    /// <summary>Marks the car as parked at <paramref name="latitude"/>, <paramref name="longitude"/>.</summary>
    public async Task ParkAsync(double latitude, double longitude)
    {
        using var scope = Scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var vehicle = await VehicleAsync(db);
        vehicle.ParkedLatitude = latitude;
        vehicle.ParkedLongitude = longitude;
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public async Task AddTelemetryAsync(TimeSpan ago, bool? engineRunning = null, double? exteriorC = null)
    {
        using var scope = Scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var vehicle = await VehicleAsync(db);
        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = Now.UtcDateTime - ago,
            EngineRunning = engineRunning,
            ExteriorTemperature = exteriorC,
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>The car's climate run, or null when the schedule started none.</summary>
    public async Task<ClimateRun?> ReadRunAsync(int vehicleId)
    {
        using var scope = Scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IClimateRunRepository>()
            .GetAsync(vehicleId, TestContext.Current.CancellationToken);
    }

    public async Task<ClimateSchedule> ReadAsync(int id)
    {
        using var scope = Scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.ClimateSchedules.AsNoTracking().Include(s => s.Vehicle)
            .SingleAsync(s => s.Id == id, TestContext.Current.CancellationToken);
    }

    public void Dispose() => _services.Dispose();
}

/// <summary>A car that answers every command as told, and remembers what it was sent.</summary>
internal sealed class FakeCommandClient : IVehicleCommandClient
{
    public List<(string Command, string Value)> Sent { get; } = [];

    /// <summary>The answer per command; one not listed succeeds.</summary>
    public Dictionary<string, CommandAnswer> Answers { get; } = [];

    /// <summary>Answers given one per send, in turn, before <see cref="Answers"/> applies.</summary>
    public Dictionary<string, Queue<CommandAnswer>> FirstAnswers { get; } = [];

    /// <summary>When set, every command waits for it before answering.</summary>
    public TaskCompletionSource? Hold { get; set; }

    public async Task<CommandAnswer> SendAsync(string vin, string command, string value, CancellationToken ct)
    {
        lock (Sent) Sent.Add((command, value));
        if (Hold is { } hold) await hold.Task.WaitAsync(ct);
        if (FirstAnswers.TryGetValue(command, out var first) && first.TryDequeue(out var next)) return next;
        return Answers.GetValueOrDefault(command, new CommandAnswer(true, true, null));
    }
}

public class ClimateScheduleRunnerTests : IDisposable
{
    // What the car answers, through the gateway, when another command is still running.
    private const string CarBusy = "return code: 8, message: Other remote command in progress. Please try again later.(3)";

    // What the car answered on mornings after a night's sleep, and what one without the feature answers.
    private const string InstructionFailed = "return code: 4, message: The remote control instruction failed, please try again later.";

    private readonly ClimateScheduleTestWorker _worker = new();

    public void Dispose() => _worker.Dispose();

    private async Task<ClimateSchedule> RunAsync(Action<ClimateSchedule>? configure = null, string? saicUser = "user")
    {
        var schedule = await _worker.AddScheduleAsync(configure, saicUser);
        await _worker.Runner.RunAsync(await _worker.ReadAsync(schedule.Id), TestContext.Current.CancellationToken);
        return await _worker.ReadAsync(schedule.Id);
    }

    [Fact]
    public async Task AllCommandsTaken_IsStarted_AndTellsTheUser()
    {
        var after = await RunAsync(s => { s.Name = "Work"; s.SeatLeftLevel = 2; });

        Assert.Equal([("climate-temperature", "21"), ("climate", "on"), ("seat-left", "2")], _worker.Car.Sent);
        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
        Assert.Null(after.LastRunFailedCommand);
        var push = Assert.Single(_worker.Push.Sent);
        Assert.Equal(NotificationCategories.ClimateScheduleStarted, push.Category);
        Assert.Equal("Climate is on", push.Title);
        Assert.Equal("Started by your schedule \"Work\" (07:30).", push.Body);
    }

    // A schedule before the usual departure starts at another time each day, not at its own.
    [Fact]
    public async Task TheNotification_NamesTheTimeOfThisRun()
    {
        await RunAsync(s =>
        {
            s.StartTime = new TimeOnly(6, 0);
            s.NextRunUtc = ClimateScheduleTestWorker.Now.UtcDateTime;
        });

        Assert.Equal("Started by your 07:30 schedule.", Assert.Single(_worker.Push.Sent).Body);
    }

    [Fact]
    public async Task AStartedRun_KeepsClimateOnForTheSchedulesLength_InItsMode()
    {
        var after = await RunAsync(s => { s.DurationMinutes = 30; s.Mode = ClimateScheduleMode.FrontDefrost; });

        var run = await _worker.ReadRunAsync(after.VehicleId);
        Assert.NotNull(run);
        Assert.True(run.IsActive);
        Assert.Equal(ClimateScheduleMode.FrontDefrost, run.Mode);
        Assert.Equal(ClimateScheduleTestWorker.Now.UtcDateTime, run.CycleStartedAt);
        Assert.Equal(ClimateScheduleTestWorker.Now.UtcDateTime.AddMinutes(30), run.Until);
    }

    [Fact]
    public async Task AnExtraThatFailedAfterClimateStarted_StillStartsTheRun()
    {
        _worker.Car.Answers["seat-left"] = new CommandAnswer(true, false, "seat heating unavailable");

        var after = await RunAsync(s => { s.SeatLeftLevel = 2; s.DurationMinutes = 20; });

        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
        Assert.Equal(ClimateScheduleTestWorker.Now.UtcDateTime.AddMinutes(20), (await _worker.ReadRunAsync(after.VehicleId))!.Until);
    }

    [Fact]
    public async Task ARunThatDidNotStartClimate_StartsNoClimateRun()
    {
        _worker.Car.Answers["climate"] = new CommandAnswer(true, false, "vehicle offline");

        var after = await RunAsync(s => s.DurationMinutes = 30);

        Assert.Null(await _worker.ReadRunAsync(after.VehicleId));
    }

    [Fact]
    public async Task ClimateRefused_IsFailed_AndSendsNothingAfterIt()
    {
        _worker.Car.Answers["climate"] = new CommandAnswer(true, false, "vehicle offline");

        var after = await RunAsync(s => s.RearDefroster = true);

        Assert.Equal([("climate-temperature", "21"), ("climate", "on")], _worker.Car.Sent);
        Assert.Equal(ClimateScheduleOutcome.Failed, after.LastRunOutcome);
        Assert.Equal("climate", after.LastRunFailedCommand);
        Assert.Equal("vehicle offline", after.LastRunDetail);
        var push = Assert.Single(_worker.Push.Sent);
        // Nothing to switch off, so not the category with that button.
        Assert.Equal(NotificationCategories.ClimateSchedule, push.Category);
        Assert.Equal("Climate did not start", push.Title);
        Assert.Equal("The car refused your 07:30 schedule: vehicle offline", push.Body);
    }

    // Woken after a night's sleep, the car can still be busy when the climate command arrives.
    [Fact]
    public async Task ABusyCar_GetsTheCommandAgain_AndStarts()
    {
        _worker.Car.FirstAnswers["climate"] = new([new(true, false, CarBusy), new(true, false, CarBusy)]);

        var after = await RunAsync();

        Assert.Equal([("climate-temperature", "21"), ("climate", "on"), ("climate", "on"), ("climate", "on")], _worker.Car.Sent);
        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
        Assert.Equal("Climate is on", Assert.Single(_worker.Push.Sent).Title);
    }

    [Fact]
    public async Task ACarStillBusyAfterEveryRetry_IsFailed_WithItsReason()
    {
        _worker.Car.Answers["climate"] = new CommandAnswer(true, false, CarBusy);

        var after = await RunAsync();

        Assert.Equal(1 + ClimateScheduleRunner.BusyRetries, _worker.Car.Sent.Count(s => s.Command == "climate"));
        Assert.Equal(ClimateScheduleOutcome.Failed, after.LastRunOutcome);
        Assert.Equal(CarBusy, after.LastRunDetail);
    }

    [Theory]
    [InlineData(true, false, CarBusy, true)]
    [InlineData(true, false, InstructionFailed, false)]
    [InlineData(true, false, "return code: 80, message: something else", false)]
    [InlineData(true, false, "vehicle offline", false)]
    [InlineData(true, false, null, false)]
    [InlineData(false, false, null, false)]
    public void OnlyARefusalWithTheBusyCode_MeansTheCarIsBusy(bool answered, bool success, string? detail, bool busy)
    {
        Assert.Equal(busy, new CommandAnswer(answered, success, detail).CarBusy);
    }

    // A car that slept through the night can answer code 4 to the climate command, and take it a little later.
    [Fact]
    public async Task AClimateCommandNotCarriedOut_GoesAgainAfterAWhile_AndStarts()
    {
        _worker.Car.FirstAnswers["climate"] = new([new(true, false, InstructionFailed), new(true, false, InstructionFailed)]);

        var after = await RunAsync();

        Assert.Equal([("climate-temperature", "21"), ("climate", "on"), ("climate", "on"), ("climate", "on")], _worker.Car.Sent);
        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
        Assert.Equal("Climate is on", Assert.Single(_worker.Push.Sent).Title);
    }

    [Fact]
    public async Task ACarBusyAndThenNotCarryingItOut_GetsBothRetries()
    {
        _worker.Car.FirstAnswers["climate"] = new([new(true, false, CarBusy), new(true, false, InstructionFailed)]);

        var after = await RunAsync();

        Assert.Equal(3, _worker.Car.Sent.Count(s => s.Command == "climate"));
        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
    }

    [Fact]
    public async Task AClimateCommandNotCarriedOutAfterEveryRetry_IsFailed_WithItsReason()
    {
        _worker.Car.Answers["climate"] = new CommandAnswer(true, false, InstructionFailed);

        var after = await RunAsync(s => s.RearDefroster = true);

        Assert.Equal(1 + ClimateScheduleRunner.InstructionFailedRetries, _worker.Car.Sent.Count(s => s.Command == "climate"));
        Assert.DoesNotContain(_worker.Car.Sent, s => s.Command == "rear-defroster");
        Assert.Equal(ClimateScheduleOutcome.Failed, after.LastRunOutcome);
        Assert.Equal(InstructionFailed, after.LastRunDetail);
        Assert.Equal("Climate did not start", Assert.Single(_worker.Push.Sent).Title);
    }

    // Once climate is on the car is awake: an extra it does not carry out is most likely one it does not have.
    [Fact]
    public async Task AnExtraNotCarriedOutAfterClimateStarted_IsNotSentAgain()
    {
        _worker.Car.Answers["seat-left"] = new CommandAnswer(true, false, InstructionFailed);

        var after = await RunAsync(s => s.SeatLeftLevel = 2);

        Assert.Single(_worker.Car.Sent, s => s.Command == "seat-left");
        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
        Assert.Equal("seat-left", after.LastRunFailedCommand);
    }

    [Theory]
    [InlineData(true, false, InstructionFailed, true)]
    [InlineData(true, false, CarBusy, false)]
    [InlineData(true, false, "return code: 40, message: something else", false)]
    [InlineData(true, true, InstructionFailed, false)]
    [InlineData(false, false, null, false)]
    public void OnlyARefusalWithCode4_MeansTheInstructionFailed(bool answered, bool success, string? detail, bool failed)
    {
        Assert.Equal(failed, new CommandAnswer(answered, success, detail).InstructionFailed);
    }

    [Fact]
    public async Task NoAnswer_IsUnconfirmed()
    {
        _worker.Car.Answers["climate"] = CommandAnswer.NoAnswer;

        var after = await RunAsync();

        Assert.Equal(ClimateScheduleOutcome.Unconfirmed, after.LastRunOutcome);
        Assert.Equal("Climate may not have started", Assert.Single(_worker.Push.Sent).Title);
    }

    [Fact]
    public async Task AnExtraFailingAfterClimateStarted_IsStillStarted_AndNamesTheExtra()
    {
        _worker.Car.Answers["seat-right"] = new CommandAnswer(true, false, "seat heating unavailable");

        var after = await RunAsync(s => s.SeatRightLevel = 1);

        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
        Assert.Equal("seat-right", after.LastRunFailedCommand);
        Assert.Equal("Started by your 07:30 schedule, but passenger seat heating did not work.",
            Assert.Single(_worker.Push.Sent).Body);
    }

    [Fact]
    public async Task ACarBeingDriven_IsSkipped_WithoutCommandsOrPush()
    {
        await _worker.AddTelemetryAsync(TimeSpan.FromMinutes(1), engineRunning: true);

        var after = await RunAsync();

        Assert.Empty(_worker.Car.Sent);
        Assert.Empty(_worker.Push.Sent);
        Assert.Equal(ClimateScheduleOutcome.SkippedDriving, after.LastRunOutcome);
    }

    [Fact]
    public async Task ARecentMildReading_SkipsAColdOnlySchedule()
    {
        await _worker.AddTelemetryAsync(TimeSpan.FromHours(1), exteriorC: 12);

        var after = await RunAsync(s => s.OnlyBelowC = 5);

        Assert.Empty(_worker.Car.Sent);
        Assert.Empty(_worker.Push.Sent);
        Assert.Equal(ClimateScheduleOutcome.SkippedTemperature, after.LastRunOutcome);
    }

    // The car sends 0 while parked without having measured it: the reading before it still says mild.
    [Fact]
    public async Task AParkedZeroAfterAMildReading_DoesNotRunAColdOnlySchedule()
    {
        await _worker.AddTelemetryAsync(TimeSpan.FromHours(2), engineRunning: true, exteriorC: 22);
        await _worker.AddTelemetryAsync(TimeSpan.FromHours(1), engineRunning: false, exteriorC: 0);

        var after = await RunAsync(s => s.OnlyBelowC = 5);

        Assert.Empty(_worker.Car.Sent);
        Assert.Equal(ClimateScheduleOutcome.SkippedTemperature, after.LastRunOutcome);
    }

    // With the last measured reading too old to go by, the forecast decides, not the 0.
    [Fact]
    public async Task AParkedZeroAfterAnOldMildReading_LeavesItToTheForecast()
    {
        await _worker.ParkAsync(52.37, 4.89);
        _worker.Weather.TemperatureC = 12;
        await _worker.AddTelemetryAsync(TimeSpan.FromHours(5), engineRunning: true, exteriorC: 22);
        await _worker.AddTelemetryAsync(TimeSpan.FromHours(1), engineRunning: false, exteriorC: 0);

        var after = await RunAsync(s => s.OnlyBelowC = 5);

        Assert.Equal(ClimateScheduleOutcome.SkippedTemperature, after.LastRunOutcome);
        Assert.Single(_worker.Weather.Asked);
    }

    [Fact]
    public async Task AParkedZeroInTheCold_RunsAColdOnlySchedule()
    {
        await _worker.ParkAsync(52.37, 4.89);
        _worker.Weather.TemperatureC = 12;
        await _worker.AddTelemetryAsync(TimeSpan.FromHours(9), engineRunning: false, exteriorC: 2);
        await _worker.AddTelemetryAsync(TimeSpan.FromHours(1), engineRunning: false, exteriorC: 0);

        var after = await RunAsync(s => s.OnlyBelowC = 5);

        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
        Assert.Empty(_worker.Weather.Asked);
    }

    [Fact]
    public async Task AnOldMildReading_DoesNotDecideTheRun()
    {
        await _worker.AddTelemetryAsync(TimeSpan.FromHours(5), exteriorC: 12);

        var after = await RunAsync(s => s.OnlyBelowC = 5);

        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
    }

    [Fact]
    public async Task WithoutARecentReading_TheForecastForTheParkedSpotDecides()
    {
        await _worker.ParkAsync(52.37, 4.89);
        _worker.Weather.TemperatureC = 12;

        var after = await RunAsync(s => s.OnlyBelowC = 5);

        Assert.Empty(_worker.Car.Sent);
        Assert.Equal(ClimateScheduleOutcome.SkippedTemperature, after.LastRunOutcome);
        Assert.Equal((52.37, 4.89), Assert.Single(_worker.Weather.Asked));
    }

    [Fact]
    public async Task AColdForecast_LetsAColdOnlyScheduleRun()
    {
        await _worker.ParkAsync(52.37, 4.89);
        _worker.Weather.TemperatureC = -2;

        var after = await RunAsync(s => s.OnlyBelowC = 5);

        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
    }

    [Fact]
    public async Task ARecentReading_WinsOverTheForecast()
    {
        await _worker.ParkAsync(52.37, 4.89);
        await _worker.AddTelemetryAsync(TimeSpan.FromHours(1), exteriorC: 2);
        _worker.Weather.TemperatureC = 12;

        var after = await RunAsync(s => s.OnlyBelowC = 5);

        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
        Assert.Empty(_worker.Weather.Asked);
    }

    [Fact]
    public async Task WithTheForecastOff_ARunWithoutAReadingGoesAhead()
    {
        await _worker.ParkAsync(52.37, 4.89);
        _worker.Weather.Enabled = false;
        _worker.Weather.TemperatureC = 12;

        var after = await RunAsync(s => s.OnlyBelowC = 5);

        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
        Assert.Empty(_worker.Weather.Asked);
    }

    [Fact]
    public async Task ACarWhoseAccountIsNotKnownYet_FailsWithoutSendingAnything()
    {
        var after = await RunAsync(saicUser: null);

        Assert.Empty(_worker.Car.Sent);
        Assert.Equal(ClimateScheduleOutcome.Failed, after.LastRunOutcome);
        Assert.Equal("The car refused your 07:30 schedule.", Assert.Single(_worker.Push.Sent).Body);
    }
}

public class ClimateScheduleServiceTests : IDisposable
{
    private readonly ClimateScheduleTestWorker _worker = new();

    public void Dispose() => _worker.Dispose();

    private async Task PassAsync(ClimateScheduleService service)
    {
        await service.RunPassAsync(TestContext.Current.CancellationToken);
        await Task.WhenAll(service.StartedRuns);
    }

    [Fact]
    public async Task ADueRepeatingSchedule_RunsAndMovesOnToItsNextDay()
    {
        var schedule = await _worker.AddScheduleAsync();

        await PassAsync(_worker.Service());

        var after = await _worker.ReadAsync(schedule.Id);
        Assert.True(after.Enabled);
        // Friday 07:30 in Amsterdam, a week on.
        Assert.Equal(new DateTime(2026, 10, 16, 5, 30, 0), after.NextRunUtc);
        Assert.Equal(ClimateScheduleTestWorker.Now.UtcDateTime, after.LastRunAt);
        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
    }

    [Fact]
    public async Task ADueDepartureSchedule_MovesOnToTheNextUsualDeparture()
    {
        var home = await _worker.AddHomeAsync();
        await _worker.ParkAsync(52.37, 4.89);
        _worker.Departures.LeaveOnWeekdays(ClimateScheduleTestWorker.Now.UtcDateTime, new TimeOnly(7, 45));
        var schedule = await _worker.AddScheduleAsync(s =>
        {
            s.Days = ClimateScheduleDays.Monday | ClimateScheduleDays.Friday;
            s.DepartureLeadMinutes = 15;
            s.PlaceId = home.Id;
        });

        await PassAsync(_worker.Service());

        var after = await _worker.ReadAsync(schedule.Id);
        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
        // Monday 12 October, 07:30 in Amsterdam: a quarter of an hour before 07:45.
        Assert.Equal(new DateTime(2026, 10, 12, 5, 30, 0), after.NextRunUtc);
    }

    [Fact]
    public async Task ADepartureScheduleWithoutARoutine_GetsItsFirstRunOnceOneShows()
    {
        var home = await _worker.AddHomeAsync();
        var schedule = await _worker.AddScheduleAsync(s =>
        {
            s.DepartureLeadMinutes = 15;
            s.PlaceId = home.Id;
            s.NextRunUtc = null;
        });
        var service = _worker.Service();

        await PassAsync(service);
        Assert.Null((await _worker.ReadAsync(schedule.Id)).NextRunUtc);

        // An hour on, with a routine of 07:50 on weekdays: next Friday, 07:35.
        _worker.Departures.LeaveOnWeekdays(ClimateScheduleTestWorker.Now.UtcDateTime, new TimeOnly(7, 50));
        _worker.Clock.Advance(ClimateScheduleService.DepartureRefreshInterval);
        await PassAsync(service);

        Assert.Equal(new DateTime(2026, 10, 16, 5, 35, 0), (await _worker.ReadAsync(schedule.Id)).NextRunUtc);
    }

    [Fact]
    public async Task ADepartureSchedule_SkipsACarParkedAwayFromItsPlace()
    {
        var home = await _worker.AddHomeAsync();
        await _worker.ParkAsync(52.16, 5.39);
        _worker.Departures.LeaveOnWeekdays(ClimateScheduleTestWorker.Now.UtcDateTime, new TimeOnly(7, 45));
        var schedule = await _worker.AddScheduleAsync(s =>
        {
            s.DepartureLeadMinutes = 15;
            s.PlaceId = home.Id;
        });

        await PassAsync(_worker.Service());

        Assert.Empty(_worker.Car.Sent);
        Assert.Equal(ClimateScheduleOutcome.SkippedAway, (await _worker.ReadAsync(schedule.Id)).LastRunOutcome);
    }

    [Fact]
    public async Task ADueOneOffSchedule_RunsAndSwitchesItselfOff()
    {
        var schedule = await _worker.AddScheduleAsync(s => s.Days = ClimateScheduleDays.None);

        await PassAsync(_worker.Service());

        var after = await _worker.ReadAsync(schedule.Id);
        Assert.False(after.Enabled);
        Assert.Null(after.NextRunUtc);
        Assert.Equal(ClimateScheduleOutcome.Started, after.LastRunOutcome);
    }

    [Fact]
    public async Task ARunFoundLongAfterItWasDue_IsMissed_WithoutCommandsOrPush()
    {
        var dueAt = ClimateScheduleTestWorker.Now.UtcDateTime;
        var schedule = await _worker.AddScheduleAsync();
        _worker.Clock.Advance(TimeSpan.FromMinutes(20));

        await PassAsync(_worker.Service());

        var after = await _worker.ReadAsync(schedule.Id);
        Assert.Empty(_worker.Car.Sent);
        Assert.Empty(_worker.Push.Sent);
        Assert.Equal(ClimateScheduleOutcome.Missed, after.LastRunOutcome);
        Assert.Equal(dueAt, after.LastRunAt);
        Assert.Equal(new DateTime(2026, 10, 16, 5, 30, 0), after.NextRunUtc);
    }

    [Fact]
    public async Task ARunCutShortByARestart_IsUnconfirmedOnTheFirstPass()
    {
        var schedule = await _worker.AddScheduleAsync(s =>
        {
            s.NextRunUtc = ClimateScheduleTestWorker.Now.UtcDateTime.AddDays(7);
            s.LastRunOutcome = ClimateScheduleOutcome.Running;
        });

        await PassAsync(_worker.Service());

        Assert.Equal(ClimateScheduleOutcome.Unconfirmed, (await _worker.ReadAsync(schedule.Id)).LastRunOutcome);
    }

    [Fact]
    public async Task ASecondScheduleForACarStillRunning_WaitsForTheNextPass()
    {
        var first = await _worker.AddScheduleAsync();
        var second = await _worker.AddScheduleAsync(s => s.StartTime = new TimeOnly(7, 31));
        _worker.Car.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = _worker.Service();

        await service.RunPassAsync(TestContext.Current.CancellationToken);
        var waiting = await _worker.ReadAsync(second.Id);
        _worker.Car.Hold.SetResult();
        await Task.WhenAll(service.StartedRuns);

        Assert.Equal(ClimateScheduleOutcome.Started, (await _worker.ReadAsync(first.Id)).LastRunOutcome);
        Assert.Null(waiting.LastRunOutcome);
        Assert.Equal(ClimateScheduleTestWorker.Now.UtcDateTime, waiting.NextRunUtc);
    }
}
