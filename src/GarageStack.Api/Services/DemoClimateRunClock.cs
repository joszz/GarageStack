using GarageStack.Api.Hubs;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Data.Demo;
using Microsoft.AspNetCore.SignalR;

namespace GarageStack.Api.Services;

/// <summary>
/// Demo mode's stand-in for the Worker's ClimateRunService, which demo mode does not run. It asks
/// <see cref="ClimateRunPlanner"/> the same questions: a restart is counted as the car starting
/// climate again at once, and a run that ends switches the demo car's climate off, so the climate
/// card's countdown, extend and stop behave as they would with a car.
/// </summary>
internal sealed class DemoClimateRunClock(
    IServiceScopeFactory scopeFactory,
    DemoTelemetryRepository car,
    IHubContext<TelemetryHub> hub,
    ClimateRunBroadcaster broadcaster,
    TimeProvider time,
    ILogger<DemoClimateRunClock> logger) : BackgroundService
{
    internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunPassAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Demo climate runs pass failed");
            }
        }
    }

    internal async Task RunPassAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var runs = scope.ServiceProvider.GetRequiredService<IClimateRunRepository>();

        foreach (var run in await runs.ListActiveAsync(ct))
        {
            var now = time.GetUtcNow().UtcDateTime;
            // The demo car only drives or switches climate off when someone says so, through the
            // demo controls or the climate card, and the card's switch stops the run itself.
            var decision = ClimateRunPlanner.Next(run, now, ClimateRunObservation.Nothing);
            if (decision.Action == ClimateRunAction.Wait) continue;

            // Demo mode sends no push; the run is only marked, as the Worker marks it.
            if (decision.Action == ClimateRunAction.NotifyEnding)
            {
                await runs.UpdateAsync(run.VehicleId, r =>
                {
                    if (!r.IsActive || r.EndingNotifiedAt is not null) return false;
                    r.EndingNotifiedAt = now;
                    return true;
                }, run.Id, ct);
                continue;
            }

            var ended = decision.Action == ClimateRunAction.End;
            await runs.UpdateAsync(run.VehicleId, r =>
            {
                if (!r.IsActive) return false;
                if (ended)
                {
                    r.EndedAt = now;
                    r.EndReason = decision.Reason;
                }
                else
                {
                    r.CycleStartedAt = now;
                    r.Restarts++;
                }
                return true;
            }, run.Id, ct);

            if (ended && car.ApplyCommand(run.VehicleId, ClimateSchedulePlan.ClimateCommand, "off") is null
                && await car.GetMergedLatestAsync(run.VehicleId, ct) is { } snapshot)
                await hub.Clients.Group(TelemetryHub.GroupFor(run.VehicleId)).SendAsync("telemetryUpdated", snapshot, ct);

            await broadcaster.ChangedAsync(run.VehicleId, ct);
        }
    }
}
