using System.Collections.Concurrent;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Services;

namespace GarageStack.Worker.Services;

/// <summary>
/// Runs climate schedules when they are due, and has <see cref="ClimateScheduleAnnouncer"/> say so
/// shortly before. Each due schedule is claimed first (its next run
/// moved on, or a one-off switched off), so a Worker that restarts mid-run never runs it twice. A
/// run takes up to a few minutes (each command up to ~30 s), so it goes on in the background and
/// the next look for due schedules is not held up; one car runs one schedule at a time.
/// </summary>
public sealed class ClimateScheduleService(
    ILogger<ClimateScheduleService> logger,
    IServiceScopeFactory scopeFactory,
    ClimateScheduleRunner runner,
    ClimateScheduleAnnouncer announcer,
    TimeProvider time) : PeriodicBackgroundService(logger)
{
    /// <summary>
    /// A run found this late is recorded as missed rather than started: the Worker was down when it
    /// was due, and a car warmed long after the driver left is no use.
    /// </summary>
    internal static readonly TimeSpan MissedAfter = TimeSpan.FromMinutes(10);

    /// <summary>How often schedules before the usual departure have their next run worked out again.</summary>
    internal static readonly TimeSpan DepartureRefreshInterval = TimeSpan.FromHours(1);

    /// <summary>
    /// A departure schedule due sooner than this keeps the run it has: the routine moving a little
    /// is no reason to start it a few minutes earlier or later than the page has said for hours.
    /// </summary>
    internal static readonly TimeSpan DepartureRefreshKeepsWithin = TimeSpan.FromMinutes(30);

    // Vehicles with a run in progress. A schedule due while its car is busy waits for the next pass.
    private readonly ConcurrentDictionary<int, byte> _busyVehicles = new();
    private bool _recoveredInterruptedRuns;
    private DateTime? _departuresRefreshedAt;

    protected override string Name => "Climate schedules";

    // A schedule starts within this long of its time.
    protected override TimeSpan Interval => TimeSpan.FromSeconds(15);

    // Lets the MQTT connection come up first, so the answer to a run's first command is not missed.
    protected override TimeSpan InitialDelay => TimeSpan.FromSeconds(30);

    /// <summary>The runs started by the last pass, for tests to wait on.</summary>
    internal IReadOnlyList<Task> StartedRuns { get; private set; } = [];

    protected override Task RunOnceAsync(CancellationToken ct) => RunPassAsync(ct);

    internal async Task RunPassAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var schedules = scope.ServiceProvider.GetRequiredService<IClimateScheduleRepository>();

        if (!_recoveredInterruptedRuns)
        {
            await schedules.MarkInterruptedAsync(ct);
            _recoveredInterruptedRuns = true;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var departures = scope.ServiceProvider.GetRequiredService<DepartureLookup>();
        if (_departuresRefreshedAt is not { } refreshed || now - refreshed >= DepartureRefreshInterval)
        {
            await RefreshDepartureRunsAsync(schedules, departures, now, ct);
            _departuresRefreshedAt = now;
        }

        var started = new List<Task>();
        foreach (var due in await schedules.GetDueAsync(now, ct))
        {
            if (!_busyVehicles.TryAdd(due.VehicleId, 0)) continue;

            var dueAt = DateTime.SpecifyKind(due.NextRunUtc!.Value, DateTimeKind.Utc);
            var missed = now - dueAt > MissedAfter;
            var zone = ZoneOf(due);
            var usual = due.StartsBeforeDeparture
                ? await departures.ForPlaceAsync(due.VehicleId, due.PlaceId, zone, now, ct)
                : null;
            var claimed = await schedules.TryClaimAsync(due, s => Claim(s, now, dueAt, missed, zone, usual), ct);

            if (!claimed || missed)
            {
                _busyVehicles.TryRemove(due.VehicleId, out _);
                if (claimed)
                    logger.LogWarning("Climate schedule {ScheduleId} was due at {DueAt:u} and is missed", due.Id, dueAt);
                continue;
            }

            started.Add(RunInBackground(due, ct));
        }

        StartedRuns = started;

        // Last, so telling about a run to come never holds up one that is due.
        await announcer.AnnounceUpcomingAsync(schedules, ct);
    }

    /// <summary>
    /// Works out the next run of every schedule before the usual departure again, from the routine
    /// as it stands: one that had none gets its first run once the car shows a routine, and one
    /// whose routine changed follows it. A run due within <see cref="DepartureRefreshKeepsWithin"/>
    /// is kept as it is.
    /// </summary>
    internal async Task RefreshDepartureRunsAsync(
        IClimateScheduleRepository schedules, DepartureLookup departures, DateTime nowUtc, CancellationToken ct)
    {
        foreach (var schedule in await schedules.ListBeforeDepartureAsync(ct))
        {
            if (schedule.NextRunUtc is { } next && DateTime.SpecifyKind(next, DateTimeKind.Utc) - nowUtc < DepartureRefreshKeepsWithin)
                continue;

            var zone = ZoneOf(schedule);
            var usual = await departures.ForPlaceAsync(schedule.VehicleId, schedule.PlaceId, zone, nowUtc, ct);
            var run = ClimateScheduleCalendar.NextRunUtc(schedule, zone, nowUtc, usual);
            if (run == schedule.NextRunUtc) continue;

            await schedules.UpdateAsync(schedule.VehicleId, schedule.Id, s =>
            {
                // Only while it still starts before a departure and is on: an edit since wins.
                if (s.Enabled && s.StartsBeforeDeparture) s.NextRunUtc = ClimateScheduleCalendar.NextRunUtc(s, zone, nowUtc, usual);
            }, ct);
            logger.LogInformation("Climate schedule {ScheduleId} before the usual departure now runs next at {Next:u}",
                schedule.Id, run);
        }
    }

    /// <summary>
    /// Moves a due schedule on: a repeating one to its next run after this one, a one-off off.
    /// Its last run starts as running, or as missed. <paramref name="usual"/> is the routine a
    /// schedule before the usual departure goes by.
    /// </summary>
    internal static void Claim(
        ClimateSchedule schedule, DateTime nowUtc, DateTime dueAtUtc, bool missed, TimeZoneInfo zone, UsualDepartures? usual = null)
    {
        if (schedule.Days == ClimateScheduleDays.None)
        {
            schedule.Enabled = false;
            schedule.NextRunUtc = null;
        }
        else
        {
            var after = nowUtc > dueAtUtc ? nowUtc : dueAtUtc;
            schedule.NextRunUtc = ClimateScheduleCalendar.NextRunUtc(schedule, zone, after, usual);
        }

        schedule.LastRunAt = missed ? dueAtUtc : nowUtc;
        schedule.LastRunOutcome = missed ? ClimateScheduleOutcome.Missed : ClimateScheduleOutcome.Running;
        schedule.LastRunFailedCommand = null;
        schedule.LastRunDetail = null;
    }

    // The API only saves zones it knows, so this falls back only if the host lost its zone data.
    private TimeZoneInfo ZoneOf(ClimateSchedule schedule)
    {
        if (TimeZoneInfo.TryFindSystemTimeZoneById(schedule.TimeZoneId, out var zone)) return zone;

        logger.LogWarning("Time zone {TimeZone} of climate schedule {ScheduleId} is unknown on this host; using UTC",
            schedule.TimeZoneId, schedule.Id);
        return TimeZoneInfo.Utc;
    }

    private async Task RunInBackground(ClimateSchedule schedule, CancellationToken ct)
    {
        // Off the pass that found it, so its commands wait without holding up other cars' schedules.
        await Task.Yield();
        try
        {
            await runner.RunAsync(schedule, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutting down: the next start marks the run unconfirmed.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Climate schedule {ScheduleId} run failed", schedule.Id);
            await MarkUnconfirmedAsync(schedule);
        }
        finally
        {
            _busyVehicles.TryRemove(schedule.VehicleId, out _);
        }
    }

    // So the page does not show the run as still going until the next Worker start.
    private async Task MarkUnconfirmedAsync(ClimateSchedule schedule)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var schedules = scope.ServiceProvider.GetRequiredService<IClimateScheduleRepository>();
            await schedules.UpdateAsync(schedule.VehicleId, schedule.Id, s =>
            {
                if (s.LastRunOutcome == ClimateScheduleOutcome.Running)
                    s.LastRunOutcome = ClimateScheduleOutcome.Unconfirmed;
            }, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not mark climate schedule {ScheduleId}'s failed run as unconfirmed", schedule.Id);
        }
    }
}
