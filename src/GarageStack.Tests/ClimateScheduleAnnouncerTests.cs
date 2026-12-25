using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.Extensions.DependencyInjection;

namespace GarageStack.Tests;

public class ClimateScheduleAnnouncerTests : IDisposable
{
    // The test worker's clock stands at 07:30 in Amsterdam on a Friday.
    private static readonly DateTime Now = ClimateScheduleTestWorker.Now.UtcDateTime;

    private readonly ClimateScheduleTestWorker _worker = new();

    public void Dispose() => _worker.Dispose();

    private Task<ClimateSchedule> AddAsync(int minutesAhead, Action<ClimateSchedule>? configure = null) =>
        _worker.AddScheduleAsync(s =>
        {
            s.StartTime = new TimeOnly(7, 30).AddMinutes(minutesAhead);
            s.NextRunUtc = Now.AddMinutes(minutesAhead);
            configure?.Invoke(s);
        });

    private async Task PassAsync()
    {
        var service = _worker.Service();
        await service.RunPassAsync(TestContext.Current.CancellationToken);
        await Task.WhenAll(service.StartedRuns);
    }

    [Fact]
    public async Task ARunAQuarterOfAnHourAhead_IsAnnouncedOnce_NamingTheRun()
    {
        var schedule = await AddAsync(15, s => s.Name = "Work");

        await PassAsync();
        await PassAsync();

        var push = Assert.Single(_worker.Push.Sent);
        Assert.Equal("Climate starts soon", push.Title);
        Assert.Equal("Climate switches on in about 15 min, by your schedule \"Work\" (07:45).", push.Body);
        Assert.Equal($"climate-schedule-soon-{schedule.Id}-20261009T0545", push.Category);
        // Of no use to a phone that comes online after the run.
        Assert.Equal(TimeSpan.FromMinutes(15), Assert.Single(_worker.Push.TimesToLive));
        Assert.Empty(_worker.Car.Sent);
    }

    [Fact]
    public async Task ARunFurtherAhead_IsNotAnnouncedYet()
    {
        await AddAsync(16);

        await PassAsync();

        Assert.Empty(_worker.Push.Sent);
    }

    // It will not run, so there is nothing to skip. It still may, if that changes before its time.
    [Fact]
    public async Task ARunThatWouldNotGoAhead_IsAnnouncedOnlyOnceItWould()
    {
        await _worker.AddTelemetryAsync(TimeSpan.FromMinutes(10), engineRunning: true);
        await AddAsync(10);

        await PassAsync();
        Assert.Empty(_worker.Push.Sent);

        await _worker.AddTelemetryAsync(TimeSpan.Zero, engineRunning: false);
        await PassAsync();
        Assert.Single(_worker.Push.Sent);
    }

    [Fact]
    public async Task ADepartureSchedule_IsNamedByWhenThisRunStarts()
    {
        var home = await _worker.AddHomeAsync();
        await _worker.ParkAsync(52.37, 4.89);
        await AddAsync(10, s =>
        {
            s.StartTime = new TimeOnly(6, 0);
            s.DepartureLeadMinutes = 15;
            s.PlaceId = home.Id;
        });

        await PassAsync();

        Assert.Equal("Climate switches on in about 10 min, by your 07:40 schedule.", Assert.Single(_worker.Push.Sent).Body);
    }

    [Fact]
    public async Task ASkippedRun_NeitherRunsNorSaysAnything()
    {
        var schedule = await AddAsync(10);
        using (var scope = _worker.Scopes.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IClimateScheduleRepository>().UpdateAsync(
                schedule.VehicleId, schedule.Id,
                s => ClimateScheduleSkip.TrySkip(s, s.NextRunUtc!.Value, ZoneTime.FindOrUtc(s.TimeZoneId), Now, null),
                TestContext.Current.CancellationToken);
        }

        await PassAsync();
        _worker.Clock.Advance(TimeSpan.FromMinutes(10));
        await PassAsync();

        Assert.Empty(_worker.Push.Sent);
        Assert.Empty(_worker.Car.Sent);
        Assert.Equal(new DateTime(2026, 10, 16, 5, 40, 0), (await _worker.ReadAsync(schedule.Id)).NextRunUtc);
    }
}
