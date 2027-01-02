using GarageStack.Api.Services;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Demo;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>A climate run in the demo, which has no Worker to keep it going.</summary>
public sealed class DemoClimateRunClockTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 7, 0, 0, TimeSpan.Zero);
    private const int CarId = 1;

    private readonly FixedTimeProvider _time = new(Start);
    private readonly DemoTelemetryRepository _car = new();
    private readonly RecordingHub _hub = new();
    private readonly ServiceProvider _services;
    private readonly DemoClimateRunClock _clock;

    public DemoClimateRunClockTests()
    {
        var name = Guid.NewGuid().ToString();
        _services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(name))
            .AddScoped<IClimateRunRepository, ClimateRunRepository>()
            .BuildServiceProvider();
        _clock = new DemoClimateRunClock(
            _services.GetRequiredService<IServiceScopeFactory>(), _car, _hub,
            new ClimateRunBroadcaster(_hub, NullLogger<ClimateRunBroadcaster>.Instance), _time,
            NullLogger<DemoClimateRunClock>.Instance);
    }

    public async ValueTask DisposeAsync()
    {
        _clock.Dispose();
        await _services.DisposeAsync();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task StartRunAsync(int minutes)
    {
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Vehicles.Add(new Vehicle { Id = CarId, Vin = "FAKEVN00000000001" });
        await db.SaveChangesAsync(Ct);
        Assert.Null(_car.ApplyCommand(CarId, ClimateSchedulePlan.ClimateCommand, "on"));
        var now = Start.UtcDateTime;
        await scope.ServiceProvider.GetRequiredService<IClimateRunRepository>().StartAsync(new ClimateRun
        {
            VehicleId = CarId,
            Mode = ClimateScheduleMode.On,
            StartedAt = now,
            CycleStartedAt = now,
            Until = now.AddMinutes(minutes),
        }, Ct);
    }

    private async Task<ClimateRun> PassAfterAsync(TimeSpan since)
    {
        _time.Advance(Start + since - _time.GetUtcNow());
        await _clock.RunPassAsync(Ct);
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().ClimateRuns.AsNoTracking().SingleAsync(Ct);
    }

    [Fact]
    public async Task ARun_IsStartedAgainEachCycle_AndSwitchesTheDemoCarOffAtItsEnd()
    {
        await StartRunAsync(30);

        Assert.Equal(0, (await PassAfterAsync(TimeSpan.FromMinutes(5))).Restarts);
        Assert.Empty(_hub.Sent);

        var restarted = await PassAfterAsync(TimeSpan.FromMinutes(11));
        Assert.Equal((1, true), (restarted.Restarts, restarted.IsActive));
        Assert.Equal(ClimateRunBroadcaster.EventName, Assert.Single(_hub.Sent).Method);

        var ended = await PassAfterAsync(TimeSpan.FromMinutes(31));
        Assert.False(ended.IsActive);
        Assert.False((await _car.GetMergedLatestAsync(CarId, Ct))!.ClimateOn);
        Assert.Contains(_hub.Sent, s => s.Method == "telemetryUpdated");

        // Over: nothing more to do.
        _hub.Sent.Clear();
        await PassAfterAsync(TimeSpan.FromMinutes(45));
        Assert.Empty(_hub.Sent);
    }
}
