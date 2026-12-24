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
                case ClimateRunAction.NotifyEnding:
                    await NotifyEndingAsync(run, now, ct);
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
                return true;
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
            return true;
        }, ct);
    }

    // Once per end: marked first, so a second Worker pass (or a restarted Worker) does not say it
    // again. An extension clears the mark, and the new end is announced in its turn.
    private async Task NotifyEndingAsync(ClimateRun run, DateTime nowUtc, CancellationToken ct)
    {
        var marked = await UpdateAsync(run, r =>
        {
            if (r.EndingNotifiedAt is not null || r.Until != run.Until) return false;
            r.EndingNotifiedAt = nowUtc;
            return true;
        }, ct);
        if (!marked) return;

        var left = run.Until - nowUtc;
        var (title, body) = BuildEndingNotification(left, strings);
        logger.LogInformation("Climate run of vehicle {VehicleId} stops in {Seconds:0}s; telling the user", run.VehicleId, left.TotalSeconds);
        // Worth nothing once climate has stopped, so a device that is offline until then gets none.
        var timeToLive = left > MinimumTimeToLive ? left : MinimumTimeToLive;
        await pushSender.SendToAllAsync(title, body, ct, NotificationCategories.ClimateRunEnding, run.VehicleId, timeToLive);
    }

    /// <summary>The shortest time a push service is asked to hold "climate stops soon".</summary>
    internal static readonly TimeSpan MinimumTimeToLive = TimeSpan.FromSeconds(30);

    /// <summary>The push saying climate stops in <paramref name="left"/>, in whole minutes, at least one.</summary>
    internal static (string Title, string Body) BuildEndingNotification(
        TimeSpan left, IStringLocalizer<NotificationStrings> strings)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling(left.TotalMinutes));
        return (strings["ClimateRunEndingTitle"].Value, strings["ClimateRunEndingBody", minutes].Value);
    }

    // Applied only to the run that was read, and only while it goes on: a stop or a new start in
    // the Api since then wins. The change itself can still decline, by returning false.
    private async Task<bool> UpdateAsync(ClimateRun run, Func<ClimateRun, bool> change, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var runs = scope.ServiceProvider.GetRequiredService<IClimateRunRepository>();
        var changed = false;
        await runs.UpdateAsync(run.VehicleId, r =>
        {
            if (!r.IsActive || !change(r)) return false;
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
            ClimateRunEnd.RestartFailed when detail is not null => strings["ClimateRunFailedBodyWithDetail", CommandReason.Describe(detail, strings)].Value,
            ClimateRunEnd.RestartFailed => strings["ClimateRunFailedBody"].Value,
            _ => strings["ClimateRunNoAnswerBody"].Value,
        });
}
