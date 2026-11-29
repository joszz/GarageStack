using System.Collections.Concurrent;
using System.Globalization;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

/// <summary>
/// Keeps climate runs going: starts climate again each time the car's own 10 minutes run out, and
/// ends a run once it has lasted as long as asked, the car is driven or someone switched climate
/// off. <see cref="ClimateRunPlanner"/> decides; this sends the command and records what happened.
/// A restart can take a few minutes (up to ~30 s a try, more when the car is busy), so it goes on
/// in the background and the next look at the other cars is not held up.
/// </summary>
public sealed class ClimateRunService(
    ILogger<ClimateRunService> logger,
    IServiceScopeFactory scopeFactory,
    IVehicleCommandClient commands,
    IPushSender pushSender,
    IStringLocalizer<NotificationStrings> strings,
    TimeProvider time) : PeriodicBackgroundService(logger)
{
    /// <summary>A speed this high is the car being driven, not a parked car's position drifting.</summary>
    internal const double MovingSpeedKmh = 3;

    // Vehicles with a restart in progress, left alone by the passes meanwhile.
    private readonly ConcurrentDictionary<int, byte> _busyVehicles = new();

    protected override string Name => "Climate runs";

    // A restart comes within this long of the cycle running out.
    protected override TimeSpan Interval => TimeSpan.FromSeconds(15);

    // Lets the MQTT connection come up first, so the answer to a restart is not missed.
    protected override TimeSpan InitialDelay => TimeSpan.FromSeconds(30);

    /// <summary>The wait before a busy car gets the restart again.</summary>
    internal TimeSpan BusyRetryDelay { get; init; } = BusyCarRetry.DefaultDelay;

    /// <summary>The restarts begun by the last pass, for tests to wait on.</summary>
    internal IReadOnlyList<Task> StartedRestarts { get; private set; } = [];

    protected override Task RunOnceAsync(CancellationToken ct) => RunPassAsync(ct);

    internal async Task RunPassAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var runs = scope.ServiceProvider.GetRequiredService<IClimateRunRepository>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var started = new List<Task>();
        foreach (var run in await runs.ListActiveAsync(ct))
        {
            if (_busyVehicles.ContainsKey(run.VehicleId)) continue;

            var now = time.GetUtcNow().UtcDateTime;
            var decision = ClimateRunPlanner.Next(run, now, await ObserveAsync(db, run, ct));
            switch (decision.Action)
            {
                case ClimateRunAction.End:
                    logger.LogInformation("Climate run of vehicle {VehicleId} ended: {Reason}", run.VehicleId, decision.Reason);
                    await EndAsync(run, decision.Reason!.Value, null, ct);
                    break;
                case ClimateRunAction.Restart when _busyVehicles.TryAdd(run.VehicleId, 0):
                    started.Add(RestartInBackground(run, ct));
                    break;
            }
        }

        StartedRestarts = started;
    }

    // Only what the car reported during the run counts: a drive from before it is no reason to stop.
    private static async Task<ClimateRunObservation> ObserveAsync(AppDbContext db, ClimateRun run, CancellationToken ct)
    {
        var moved = await db.TelemetrySnapshots.AsNoTracking()
            .AnyAsync(s => s.VehicleId == run.VehicleId && s.RecordedAt > run.StartedAt && s.Speed > MovingSpeedKmh, ct);

        var readingsFrom = ClimateRunPlanner.ClimateReadingsFrom(run);
        var climate = await db.TelemetrySnapshots.AsNoTracking()
            .Where(s => s.VehicleId == run.VehicleId && s.RecordedAt >= readingsFrom && s.ClimateOn != null)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => new { s.ClimateOn, s.RecordedAt })
            .FirstOrDefaultAsync(ct);

        return new ClimateRunObservation(moved, climate?.ClimateOn, climate?.RecordedAt);
    }

    private async Task RestartInBackground(ClimateRun run, CancellationToken ct)
    {
        // Off the pass that found it, so the command waits without holding up other cars' runs.
        await Task.Yield();
        try
        {
            await RestartAsync(run, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutting down: the next start finds the cycle run out and starts it again.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Restarting the climate run of vehicle {VehicleId} failed", run.VehicleId);
        }
        finally
        {
            _busyVehicles.TryRemove(run.VehicleId, out _);
        }
    }

    internal async Task RestartAsync(ClimateRun run, CancellationToken ct)
    {
        var mode = run.Mode.ToGatewayValue();
        logger.LogInformation("Climate run of vehicle {VehicleId}: starting climate ({Mode}) again, restart {Restart}",
            run.VehicleId, mode, run.Restarts + 1);

        // Until the car's account is known, no command can be addressed to it.
        var answer = run.Vehicle.SaicUser is null
            ? new CommandAnswer(true, false, null)
            : await commands.SendWhenFreeAsync(run.Vehicle.Vin, ClimateSchedulePlan.ClimateCommand, mode, BusyRetryDelay, time,
                retry => logger.LogInformation(
                    "Climate run of vehicle {VehicleId}: the car was busy, starting climate again in {Seconds}s ({Retry}/{Retries})",
                    run.VehicleId, BusyRetryDelay.TotalSeconds, retry, BusyCarRetry.Retries),
                ct);

        if (answer is { Answered: true, Success: true })
        {
            var restartedAt = time.GetUtcNow().UtcDateTime;
            await UpdateAsync(run, r =>
            {
                r.CycleStartedAt = restartedAt;
                r.Restarts++;
            }, ct);
            return;
        }

        var reason = answer.Answered ? ClimateRunEnd.RestartFailed : ClimateRunEnd.RestartUnanswered;
        logger.LogWarning("Climate run of vehicle {VehicleId} ended: {Reason} {Detail}", run.VehicleId, reason, answer.Detail);
        if (await EndAsync(run, reason, answer.Detail, ct))
            await NotifyFailedAsync(run, reason, answer.Detail, ct);
    }

    // True when this ended the run; false when it had ended already, or was replaced by a new one.
    private Task<bool> EndAsync(ClimateRun run, ClimateRunEnd reason, string? detail, CancellationToken ct)
    {
        var endedAt = time.GetUtcNow().UtcDateTime;
        return UpdateAsync(run, r =>
        {
            r.EndedAt = endedAt;
            r.EndReason = reason;
            r.EndDetail = detail.Truncate(ClimateRunLimits.DetailMaxLength);
        }, ct);
    }

    // Applied only to the run that was read, and only while it goes on: a stop or a new start in
    // the Api since then wins.
    private async Task<bool> UpdateAsync(ClimateRun run, Action<ClimateRun> change, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var runs = scope.ServiceProvider.GetRequiredService<IClimateRunRepository>();
        var changed = false;
        await runs.UpdateAsync(run.VehicleId, r =>
        {
            if (!r.IsActive) return false;
            change(r);
            changed = true;
            return true;
        }, run.Id, ct);

        if (changed)
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.NotifyAsync(PgChannels.ClimateRunChanged,
                run.VehicleId.ToString(CultureInfo.InvariantCulture), ct);
        }
        return changed;
    }

    private Task NotifyFailedAsync(ClimateRun run, ClimateRunEnd reason, string? detail, CancellationToken ct)
    {
        var (title, body) = BuildFailedNotification(reason, detail, strings);
        return pushSender.SendToAllAsync(title, body, ct, NotificationCategories.ClimateRunFailed, run.VehicleId);
    }

    /// <summary>The push for a restart that did not go through.</summary>
    internal static (string Title, string Body) BuildFailedNotification(
        ClimateRunEnd reason, string? detail, IStringLocalizer<NotificationStrings> strings) =>
        (strings["ClimateRunFailedTitle"].Value, reason switch
        {
            ClimateRunEnd.RestartFailed when detail is not null => strings["ClimateRunFailedBodyWithDetail", detail].Value,
            ClimateRunEnd.RestartFailed => strings["ClimateRunFailedBody"].Value,
            _ => strings["ClimateRunNoAnswerBody"].Value,
        });
}
