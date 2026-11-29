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

public sealed class ClimateRunServiceTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 11, 29, 6, 0, 0, TimeSpan.Zero);
    private const string CarBusy = "return code: 8, message: Other remote command in progress. Please try again later.(3)";

    private readonly ServiceProvider _services;
    private readonly FixedTimeProvider _clock = new(Start);
    private readonly FakeCommandClient _car = new();
    private readonly FakePushSender _push = new();
    private readonly ClimateRunService _service;

    public ClimateRunServiceTests()
    {
        var root = new InMemoryDatabaseRoot();
        var name = Guid.NewGuid().ToString();
        _services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(name, root))
            .AddScoped<IClimateRunRepository, ClimateRunRepository>()
            .BuildServiceProvider();
        _service = new ClimateRunService(
            NullLogger<ClimateRunService>.Instance, _services.GetRequiredService<IServiceScopeFactory>(),
            _car, _push, WorkerLocalizer.Notifications(), _clock)
        {
            BusyRetryDelay = TimeSpan.Zero,
        };
    }

    public void Dispose() => _services.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<int> StartRunAsync(int minutes = 30, ClimateScheduleMode mode = ClimateScheduleMode.On, string? saicUser = "user")
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001", SaicUser = saicUser };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(Ct);

        var now = _clock.GetUtcNow().UtcDateTime;
        await scope.ServiceProvider.GetRequiredService<IClimateRunRepository>().StartAsync(new ClimateRun
        {
            VehicleId = vehicle.Id,
            Mode = mode,
            StartedAt = now,
            CycleStartedAt = now,
            Until = now.AddMinutes(minutes),
        }, Ct);
        return vehicle.Id;
    }

    private async Task AddTelemetryAsync(int vehicleId, TimeSpan sinceStart, double? speed = null, bool? climateOn = null)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicleId,
            RecordedAt = Start.UtcDateTime + sinceStart,
            Speed = speed,
            ClimateOn = climateOn,
        });
        await db.SaveChangesAsync(Ct);
    }

    private async Task<ClimateRun> ReadAsync(int vehicleId)
    {
        using var scope = _services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IClimateRunRepository>().GetAsync(vehicleId, Ct))!;
    }

    private async Task PassAsync()
    {
        await _service.RunPassAsync(Ct);
        await Task.WhenAll(_service.StartedRestarts);
    }

    [Fact]
    public async Task WithinTheFirstCycle_SendsNothing()
    {
        var vehicleId = await StartRunAsync();
        _clock.Advance(TimeSpan.FromMinutes(5));

        await PassAsync();

        Assert.Empty(_car.Sent);
        Assert.True((await ReadAsync(vehicleId)).IsActive);
    }

    [Fact]
    public async Task OnceTheCycleRanOut_StartsClimateAgainInTheSameMode()
    {
        var vehicleId = await StartRunAsync(mode: ClimateScheduleMode.FrontDefrost);
        _clock.Advance(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(20));

        await PassAsync();

        Assert.Equal([("climate", "front")], _car.Sent);
        var run = await ReadAsync(vehicleId);
        Assert.True(run.IsActive);
        Assert.Equal(1, run.Restarts);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, run.CycleStartedAt);
        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task ABusyCar_GetsTheRestartAgain()
    {
        var vehicleId = await StartRunAsync();
        _car.FirstAnswers["climate"] = new Queue<CommandAnswer>([new CommandAnswer(true, false, CarBusy)]);
        _clock.Advance(TimeSpan.FromMinutes(11));

        await PassAsync();

        Assert.Equal(2, _car.Sent.Count);
        Assert.Equal(1, (await ReadAsync(vehicleId)).Restarts);
    }

    [Fact]
    public async Task ARefusedRestart_EndsTheRun_AndTellsTheUserWhy()
    {
        var vehicleId = await StartRunAsync();
        _car.Answers["climate"] = new CommandAnswer(true, false, "remote climate limit reached");
        _clock.Advance(TimeSpan.FromMinutes(11));

        await PassAsync();

        var run = await ReadAsync(vehicleId);
        Assert.False(run.IsActive);
        Assert.Equal(ClimateRunEnd.RestartFailed, run.EndReason);
        Assert.Equal("remote climate limit reached", run.EndDetail);
        var push = Assert.Single(_push.Sent);
        Assert.Equal(NotificationCategories.ClimateRunFailed, push.Category);
        Assert.Equal("Climate stopped early", push.Title);
        Assert.Equal("The car would not start climate again, so it stopped after its 10 minutes: remote climate limit reached", push.Body);
    }

    [Fact]
    public async Task AnUnansweredRestart_EndsTheRun_AndSaysItMayHaveStopped()
    {
        var vehicleId = await StartRunAsync();
        _car.Answers["climate"] = CommandAnswer.NoAnswer;
        _clock.Advance(TimeSpan.FromMinutes(11));

        await PassAsync();

        Assert.Equal(ClimateRunEnd.RestartUnanswered, (await ReadAsync(vehicleId)).EndReason);
        Assert.Equal("The car did not answer when climate was to start again, so it may have stopped.", Assert.Single(_push.Sent).Body);
    }

    [Fact]
    public async Task ACarWithoutAKnownAccount_EndsTheRunAsRefused()
    {
        var vehicleId = await StartRunAsync(saicUser: null);
        _clock.Advance(TimeSpan.FromMinutes(11));

        await PassAsync();

        Assert.Empty(_car.Sent);
        Assert.Equal(ClimateRunEnd.RestartFailed, (await ReadAsync(vehicleId)).EndReason);
    }

    [Fact]
    public async Task AtItsEnd_FinishesWithoutAPush()
    {
        var vehicleId = await StartRunAsync(minutes: 10);
        _clock.Advance(TimeSpan.FromMinutes(10));

        await PassAsync();

        var run = await ReadAsync(vehicleId);
        Assert.Equal(ClimateRunEnd.Finished, run.EndReason);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, run.EndedAt);
        Assert.Empty(_car.Sent);
        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task TwoMinutesBeforeClimateStops_TellsTheUserOnce_WhileTheNoticeStillMatters()
    {
        var vehicleId = await StartRunAsync(minutes: 10);
        _clock.Advance(TimeSpan.FromMinutes(8));

        await PassAsync();
        _clock.Advance(TimeSpan.FromSeconds(15));
        await PassAsync();

        var push = Assert.Single(_push.Sent);
        Assert.Equal(NotificationCategories.ClimateRunEnding, push.Category);
        Assert.Equal("Climate stops soon", push.Title);
        Assert.Equal("Climate switches off in about 2 min. Extend it to keep the car warm or cool.", push.Body);
        Assert.Equal(TimeSpan.FromMinutes(2), Assert.Single(_push.TimesToLive));
        Assert.NotNull((await ReadAsync(vehicleId)).EndingNotifiedAt);
        Assert.Empty(_car.Sent);
    }

    [Fact]
    public async Task ARunExtendedAfterItsNotice_IsAnnouncedAgainBeforeItsNewEnd()
    {
        var vehicleId = await StartRunAsync(minutes: 10);
        _clock.Advance(TimeSpan.FromMinutes(8));
        await PassAsync();

        using (var scope = _services.CreateScope())
        {
            var now = _clock.GetUtcNow().UtcDateTime;
            await scope.ServiceProvider.GetRequiredService<IClimateRunRepository>()
                .UpdateAsync(vehicleId, r => GarageStack.Api.Endpoints.ClimateRunEndpoints.Extend(r, now), ct: Ct);
        }
        // The first cycle runs out and is started again; its end is the run's new end.
        _clock.Advance(TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(15));
        await PassAsync();
        _clock.Advance(TimeSpan.FromMinutes(7) + TimeSpan.FromSeconds(45));
        await PassAsync();

        Assert.Single(_car.Sent);
        Assert.Equal(2, _push.Sent.Count(p => p.Category == NotificationCategories.ClimateRunEnding));
    }

    [Fact]
    public async Task ACarDrivenDuringTheRun_EndsItWithoutAnotherStart()
    {
        var vehicleId = await StartRunAsync();
        await AddTelemetryAsync(vehicleId, TimeSpan.FromMinutes(8), speed: 42);
        _clock.Advance(TimeSpan.FromMinutes(11));

        await PassAsync();

        Assert.Empty(_car.Sent);
        Assert.Equal(ClimateRunEnd.Driven, (await ReadAsync(vehicleId)).EndReason);
    }

    [Fact]
    public async Task ADriveFromBeforeTheRun_DoesNotCount()
    {
        var vehicleId = await StartRunAsync();
        await AddTelemetryAsync(vehicleId, -TimeSpan.FromMinutes(20), speed: 42);
        _clock.Advance(TimeSpan.FromMinutes(11));

        await PassAsync();

        Assert.Single(_car.Sent);
        Assert.True((await ReadAsync(vehicleId)).IsActive);
    }

    [Fact]
    public async Task ClimateSwitchedOffElsewhere_EndsTheRun()
    {
        var vehicleId = await StartRunAsync();
        await AddTelemetryAsync(vehicleId, TimeSpan.FromMinutes(4), climateOn: false);
        _clock.Advance(TimeSpan.FromMinutes(5));

        await PassAsync();

        Assert.Equal(ClimateRunEnd.SwitchedOff, (await ReadAsync(vehicleId)).EndReason);
    }

    [Fact]
    public async Task ARunStoppedWhileItsRestartWasOnTheWay_StaysStopped()
    {
        var vehicleId = await StartRunAsync();
        var hold = new TaskCompletionSource();
        _car.Hold = hold;
        _clock.Advance(TimeSpan.FromMinutes(11));

        await _service.RunPassAsync(Ct);
        using (var scope = _services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IClimateRunRepository>().UpdateAsync(vehicleId, r =>
            {
                r.EndedAt = _clock.GetUtcNow().UtcDateTime;
                r.EndReason = ClimateRunEnd.Stopped;
                return true;
            }, ct: Ct);
        }
        hold.SetResult();
        await Task.WhenAll(_service.StartedRestarts);

        var run = await ReadAsync(vehicleId);
        Assert.Equal(ClimateRunEnd.Stopped, run.EndReason);
        Assert.Equal(0, run.Restarts);
    }

    [Fact]
    public async Task ACarWithARestartOnTheWay_IsLeftAloneByTheNextPass()
    {
        await StartRunAsync();
        var hold = new TaskCompletionSource();
        _car.Hold = hold;
        _clock.Advance(TimeSpan.FromMinutes(11));

        await _service.RunPassAsync(Ct);
        var first = _service.StartedRestarts;
        await _service.RunPassAsync(Ct);
        hold.SetResult();
        await Task.WhenAll(first);

        Assert.Single(_car.Sent);
    }
}
