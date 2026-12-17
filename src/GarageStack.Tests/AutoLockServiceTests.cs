using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>
/// The Worker's walk-away locking with its database in memory and a fake line to the car: a car
/// parked at <see cref="ParkedAt"/>, polled every two and a half minutes after.
/// </summary>
public sealed class AutoLockServiceTests : IDisposable
{
    private static readonly DateTime ParkedAt = new(2026, 12, 11, 17, 0, 0, DateTimeKind.Utc);
    private const double CarLatitude = 52.0;
    private const double CarLongitude = 5.0;

    // What the car answers, through the gateway, when another command is still running.
    private const string CarBusy = "return code: 8, message: Other remote command in progress. Please try again later.(3)";

    private readonly ServiceProvider _services;
    private readonly FixedTimeProvider _clock = new(ParkedAt.AddMinutes(8));
    private readonly FakeCommandClient _car = new();
    private readonly FakePushSender _push = new();
    private readonly AutoLockService _service;

    public AutoLockServiceTests()
    {
        var root = new InMemoryDatabaseRoot();
        var name = Guid.NewGuid().ToString();
        _services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(name, root))
            .AddScoped<ITelemetryRepository>(sp => new TelemetryRepository(sp.GetRequiredService<AppDbContext>(), time: _clock))
            .AddScoped<IAutoLockRuleRepository, AutoLockRuleRepository>()
            .AddScoped<IPhonePositionRepository, PhonePositionRepository>()
            .BuildServiceProvider();
        var scopes = _services.GetRequiredService<IServiceScopeFactory>();
        var runner = new AutoLockRunner(scopes, _car, _push, WorkerLocalizer.Notifications(), _clock, NullLoggerFactory.Instance)
        {
            BusyRetryDelay = TimeSpan.Zero,
        };
        _service = new AutoLockService(NullLogger<AutoLockService>.Instance, scopes, runner, new DawarichOptions(), _clock);
    }

    public void Dispose() => _services.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AppDbContext Db(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<AppDbContext>();

    // The car, its rule, and its polls at the given minutes after parking, all unlocked unless set.
    private async Task<int> ParkAsync(
        Action<AutoLockRule>? rule = null, string? saicUser = "user", double[]? pollMinutes = null,
        Action<TelemetrySnapshot>? newestPoll = null)
    {
        using var scope = _services.CreateScope();
        var db = Db(scope);
        var vehicle = new Vehicle
        {
            Vin = "FAKEVN00000000001",
            SaicUser = saicUser,
            LastParkedAt = ParkedAt,
            ParkedLatitude = CarLatitude,
            ParkedLongitude = CarLongitude,
        };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(Ct);

        var autoLock = new AutoLockRule { VehicleId = vehicle.Id, Enabled = true };
        rule?.Invoke(autoLock);
        db.AutoLockRules.Add(autoLock);

        var minutes = pollMinutes ?? [2.5, 5, 7.5];
        for (var i = 0; i < minutes.Length; i++)
        {
            var at = ParkedAt.AddMinutes(minutes[i]);
            var poll = new TelemetrySnapshot
            {
                VehicleId = vehicle.Id,
                RecordedAt = at,
                LastVehicleStateAt = at,
                IsLocked = false,
                EngineRunning = false,
            };
            if (i == minutes.Length - 1) newestPoll?.Invoke(poll);
            db.TelemetrySnapshots.Add(poll);
        }
        await db.SaveChangesAsync(Ct);
        return vehicle.Id;
    }

    private async Task<AutoLockRule> RuleAsync(int vehicleId)
    {
        using var scope = _services.CreateScope();
        return await Db(scope).AutoLockRules.AsNoTracking().SingleAsync(r => r.VehicleId == vehicleId, Ct);
    }

    [Fact]
    public async Task LeftUnlocked_LocksTheCar_RecordsIt_AndSaysSo()
    {
        var vehicleId = await ParkAsync();

        await _service.RunPassAsync(Ct);

        Assert.Equal([("lock", "True")], _car.Sent);
        var rule = await RuleAsync(vehicleId);
        Assert.Equal(ParkedAt, rule.HandledParkedAt);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, rule.LastRunAt);
        Assert.Equal(AutoLockOutcome.Locked, rule.LastOutcome);
        Assert.Equal(AutoLockTrigger.Polls, rule.LastTrigger);
        var push = Assert.Single(_push.Sent);
        Assert.Equal(NotificationCategories.AutoLocked, push.Category);
        Assert.Equal("Car Locked Automatically", push.Title);
    }

    [Fact]
    public async Task OnePerParking()
    {
        await ParkAsync();

        await _service.RunPassAsync(Ct);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _service.RunPassAsync(Ct);

        Assert.Single(_car.Sent);
        Assert.Single(_push.Sent);
    }

    [Fact]
    public async Task TheCarRefuses_IsFailed_AndSendsTheUnlockedAlert()
    {
        _car.Answers["lock"] = new CommandAnswer(true, false, "Failed: vehicle is not reachable");
        var vehicleId = await ParkAsync();

        await _service.RunPassAsync(Ct);

        var rule = await RuleAsync(vehicleId);
        Assert.Equal(AutoLockOutcome.Failed, rule.LastOutcome);
        Assert.Equal("Failed: vehicle is not reachable", rule.LastDetail);
        var push = Assert.Single(_push.Sent);
        Assert.Equal(NotificationCategories.UnlockedParked, push.Category);
        Assert.Equal("Your car is parked and unlocked, and locking it automatically did not work", push.Body);
    }

    [Fact]
    public async Task NoAnswer_IsRecordedAsSuch()
    {
        _car.Answers["lock"] = CommandAnswer.NoAnswer;
        var vehicleId = await ParkAsync();

        await _service.RunPassAsync(Ct);

        Assert.Equal(AutoLockOutcome.NoAnswer, (await RuleAsync(vehicleId)).LastOutcome);
        Assert.Equal(NotificationCategories.UnlockedParked, Assert.Single(_push.Sent).Category);
    }

    [Fact]
    public async Task ABusyCar_GetsTheLockAgain()
    {
        _car.FirstAnswers["lock"] = new Queue<CommandAnswer>([new CommandAnswer(true, false, CarBusy)]);
        var vehicleId = await ParkAsync();

        await _service.RunPassAsync(Ct);

        Assert.Equal(2, _car.Sent.Count);
        Assert.Equal(AutoLockOutcome.Locked, (await RuleAsync(vehicleId)).LastOutcome);
    }

    [Fact]
    public async Task WithoutTheCarsAccount_SendsNothing_AndAlerts()
    {
        var vehicleId = await ParkAsync(saicUser: null);

        await _service.RunPassAsync(Ct);

        Assert.Empty(_car.Sent);
        Assert.Equal(AutoLockOutcome.Failed, (await RuleAsync(vehicleId)).LastOutcome);
        Assert.Equal(NotificationCategories.UnlockedParked, Assert.Single(_push.Sent).Category);
    }

    [Fact]
    public async Task SwitchedOff_LeavesTheCar()
    {
        await ParkAsync(r => r.Enabled = false);

        await _service.RunPassAsync(Ct);

        Assert.Empty(_car.Sent);
        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task ABootLeftOpen_LeavesTheCar()
    {
        await ParkAsync(newestPoll: p => p.TrunkOpen = true);

        await _service.RunPassAsync(Ct);

        Assert.Empty(_car.Sent);
    }

    [Fact]
    public async Task ThePhoneWalkingAway_LocksBeforeThePollsWould()
    {
        var vehicleId = await ParkAsync(r => r.UsePhone = true, pollMinutes: [2.5]);
        using (var scope = _services.CreateScope())
        {
            var db = Db(scope);
            db.PhonePositions.AddRange(
                new PhonePosition { VehicleId = vehicleId, TrackerId = "phone", RecordedAt = ParkedAt.AddMinutes(0.5), Latitude = CarLatitude, Longitude = CarLongitude, AccuracyM = 10 },
                new PhonePosition { VehicleId = vehicleId, TrackerId = "phone", RecordedAt = ParkedAt.AddMinutes(3), Latitude = CarLatitude + 0.004, Longitude = CarLongitude, AccuracyM = 10 });
            await db.SaveChangesAsync(Ct);
        }
        _clock.Advance(TimeSpan.FromMinutes(-4));

        await _service.RunPassAsync(Ct);

        Assert.Equal([("lock", "True")], _car.Sent);
        Assert.Equal(AutoLockTrigger.Phone, (await RuleAsync(vehicleId)).LastTrigger);
    }

    // The polls alone would lock it: the driver sits in the parked car, the phone with them.
    [Fact]
    public async Task TheAppAtTheCar_HoldsTheLock_UntilItGoesQuiet()
    {
        var vehicleId = await ParkAsync(r => r.UsePhone = true);
        using (var scope = _services.CreateScope())
        {
            Db(scope).PhonePositions.Add(new PhonePosition { VehicleId = vehicleId, TrackerId = "phone", RecordedAt = ParkedAt.AddMinutes(6), Latitude = CarLatitude, Longitude = CarLongitude, AccuracyM = 10 });
            await Db(scope).SaveChangesAsync(Ct);
        }

        await _service.RunPassAsync(Ct);
        Assert.Empty(_car.Sent);
        Assert.Null((await RuleAsync(vehicleId)).HandledParkedAt);

        _clock.Advance(AutoLockPolicy.AppHoldMaxAge);
        await _service.RunPassAsync(Ct);
        Assert.Equal([("lock", "True")], _car.Sent);
        Assert.Equal(AutoLockTrigger.Polls, (await RuleAsync(vehicleId)).LastTrigger);
    }
}
