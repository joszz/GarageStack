using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Worker.Services;

/// <summary>
/// Adds phone positions to saved trips: those of linked Dawarich trackers, when Dawarich is
/// configured, and those the installed app sent from a phone in the car, which need nothing set up.
/// </summary>
public class PhoneFusionService(
    ILogger<PhoneFusionService> logger, IServiceScopeFactory scopes, DawarichOptions options,
    PhoneFusionState state, TimeProvider time) : PeriodicBackgroundService(logger)
{
    private static readonly TimeSpan OutageReminderEvery = TimeSpan.FromHours(1);
    public const int BatchSize = 10;
    /// <summary>Passes a trip may fail for a reason of its own, before it is marked failed.</summary>
    public const int MaxTripAttempts = 5;
    private DateTimeOffset _retryAt;
    private readonly OutageLog _outage = new(logger, "Phone GPS fusion through Dawarich", OutageReminderEvery, time);
    // Failed passes per trip that were not Dawarich's. Kept in memory: a restart only gives a trip
    // a few more tries.
    private readonly Dictionary<long, int> _attempts = [];
    protected override string Name => "Phone GPS fusion";
    protected override TimeSpan Interval => TimeSpan.FromMinutes(3);
    protected override TimeSpan InitialDelay => TimeSpan.FromMinutes(1);

    protected override Task RunOnceAsync(CancellationToken ct) => RunPassAsync(ct);

    public async Task RunPassAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        // A Dawarich outage pauses the app's positions too: fusing a trip without the Dawarich
        // tracker linked to it would settle it before that phone's points could be added.
        if (now < _retryAt) return;
        var dawarich = options.Enabled;
        using var scope = scopes.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPhoneFusionRepository>();
        var client = scope.ServiceProvider.GetRequiredService<IDawarichClient>();
        var positions = scope.ServiceProvider.GetRequiredService<IPhonePositionRepository>();
        var unknownDriver = scope.ServiceProvider.GetRequiredService<UnknownDriverAlert>();
        if (dawarich) await repo.QueueBackfillAsync(ct);
        foreach (var id in await repo.PendingAsync(now.UtcDateTime.AddMinutes(-options.FusionDelayMinutes), BatchSize, dawarich, ct))
        {
            PhoneFusionWork? work = null;
            try
            {
                work = await repo.ReadWorkAsync(id, dawarich, ct);
                if (work is null) continue;
                var from = work.Parked?.RecordedAt ?? work.Points[0].RecordedAt;
                if (work.PreviousEnd is { } previous && from < previous) from = previous;
                var to = work.Points[^1].RecordedAt;
                var fixes = await positions.GetFixesAsync(work.VehicleId, from, to, ct);
                if (work.Trackers.Count > 0)
                {
                    var linked = (await client.GetPointsAsync(from, to, ct))
                        .Where(f => work.Trackers.Any(t => t.TrackerId == f.TrackerId));
                    fixes = [.. fixes, .. linked];
                }
                var result = TripPhoneFusion.Apply(work.Points, work.Parked, work.PreviousEnd, fixes);
                var applied = await repo.CompleteAsync(work, result, now.UtcDateTime, ct);
                _attempts.Remove(id);
                if (applied is { } outcome)
                {
                    logger.LogInformation("Phone fusion trip {TripId}: {Outcome}, {Added} points added",
                        id, outcome, outcome == PhoneFusionOutcome.Fused ? result.Points.Count - work.Points.Count : 0);
                    await unknownDriver.CheckAsync(work, result, now.UtcDateTime, ct);
                }
                else
                    logger.LogInformation("Phone fusion trip {TripId} skipped after a concurrent change", id);
            }
            catch (DawarichException ex) when (ex.BadKey)
            {
                Pause(ex, now, TimeSpan.FromMinutes(30));
                return;
            }
            catch (DawarichException ex) when (!ex.Retryable && work is not null)
            {
                // An answer Dawarich will give again: this trip fails, and the next one need not wait.
                logger.LogWarning("Phone fusion trip {TripId}: {Reason}", id, ex.Message);
                await FailAsync(repo, work, now, ct);
            }
            catch (DawarichException ex) when (work is not null)
            {
                // When Dawarich answers its health check, the trouble lies in this trip's window:
                // count it against the trip and carry on, so one trip cannot hold up the rest.
                if (await client.CheckAsync(ct) == DawarichHealth.Ok)
                {
                    var attempt = NextAttempt(id);
                    logger.LogWarning("Phone fusion trip {TripId}: {Reason} (attempt {Attempt} of {Max})",
                        id, ex.Message, attempt, MaxTripAttempts);
                    if (attempt >= MaxTripAttempts) await FailAsync(repo, work, now, ct);
                    continue;
                }
                Pause(ex, now, TimeSpan.FromMinutes(5));
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Something about this trip nobody foresaw: the ones after it need not wait for it.
                var attempt = NextAttempt(id);
                logger.LogWarning(ex, "Phone fusion trip {TripId} failed (attempt {Attempt} of {Max})", id, attempt, MaxTripAttempts);
                if (attempt < MaxTripAttempts) continue;
                _attempts.Remove(id);
                await repo.MarkFailedAsync(id, now.UtcDateTime, ct);
            }
        }

        state.Resume();
        _outage.Recovered();
    }

    private int NextAttempt(long id) => _attempts[id] = _attempts.GetValueOrDefault(id) + 1;

    private void Pause(DawarichException ex, DateTimeOffset now, TimeSpan wait)
    {
        state.Pause(ex.Reason, now.UtcDateTime);
        _outage.Failed(ex);
        _retryAt = now + wait;
    }

    private async Task FailAsync(IPhoneFusionRepository repo, PhoneFusionWork work, DateTimeOffset now, CancellationToken ct)
    {
        _attempts.Remove(work.TripId);
        await repo.CompleteAsync(work, new(work.Points, PhoneFusionOutcome.Failed), now.UtcDateTime, ct);
    }
}
