using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Worker.Services;

/// <summary>
/// Walk-away locking: looks every minute at the cars whose rule is switched on, and locks one that
/// <see cref="AutoLockPolicy"/> says was left unlocked. The lock is claimed first (the parking it is
/// for written down), so a Worker that restarts mid-lock never sends it twice. Cars are locked one
/// after another: a lock takes up to a couple of minutes, and two cars parked within that of each
/// other are rare.
/// </summary>
public sealed class AutoLockService(
    ILogger<AutoLockService> logger,
    IServiceScopeFactory scopeFactory,
    AutoLockRunner runner,
    DawarichOptions dawarich,
    TimeProvider time) : PeriodicBackgroundService(logger)
{
    // Enough polls to span the five minutes ParkedProblem asks for, at the gateway's pace after parking.
    private const int StatusReadingsToWeigh = 20;

    protected override string Name => "Walk-away locking";

    // The gateway polls a parked car about every 2.5 minutes; a minute catches each poll soon enough.
    protected override TimeSpan Interval => TimeSpan.FromMinutes(1);

    // Lets the MQTT connection come up first, so the lock's answer is not missed.
    protected override TimeSpan InitialDelay => TimeSpan.FromSeconds(30);

    protected override Task RunOnceAsync(CancellationToken ct) => RunPassAsync(ct);

    internal async Task RunPassAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var rules = scope.ServiceProvider.GetRequiredService<IAutoLockRuleRepository>();
        var telemetry = scope.ServiceProvider.GetRequiredService<ITelemetryRepository>();

        foreach (var vehicle in await rules.GetEnabledAsync(ct))
        {
            if (vehicle.AutoLock is not { } rule || vehicle.LastParkedAt is not { } parkedAt
                || rule.HandledParkedAt == parkedAt) continue;

            var snapshot = await telemetry.GetMergedLatestAsync(vehicle.Id, ct);
            // Without what the car does not have or report, as the parked alerts read the polls.
            var readings = (await telemetry.GetStatusReadingsAsync(vehicle.Id, StatusReadingsToWeigh, ct))
                .Select(r => r with { State = VehicleEquipment.WithoutMissingEquipment(r.State, vehicle) })
                .ToList();

            var now = time.GetUtcNow().UtcDateTime;
            var decision = AutoLockPolicy.Evaluate(vehicle, snapshot?.EngineRunning, readings, [], now);
            if (AutoLockPolicy.WantsPhone(vehicle, decision, now))
            {
                var fixes = await PhoneFixesAsync(scope.ServiceProvider, vehicle.Id, parkedAt - AutoLockPolicy.PhoneNearLeadTime, now, ct);
                var withPhone = AutoLockPolicy.Evaluate(vehicle, snapshot?.EngineRunning, readings, fixes, now);
                // Said only while it changes something: the polls alone would have locked the car.
                if (decision.State == AutoLockState.Due && withPhone.State == AutoLockState.HeldByPhone)
                    logger.LogInformation(
                        "Walk-away locking of vehicleId={VehicleId} held: a phone was last seen at the car", vehicle.Id);
                decision = withPhone;
            }
            if (decision is not { State: AutoLockState.Due, Trigger: { } trigger }) continue;

            // Recorded as unanswered until the car answers: a restart in between leaves it so.
            var claimed = await rules.TryClaimAsync(rule, r =>
            {
                r.HandledParkedAt = parkedAt;
                r.LastRunAt = now;
                r.LastTrigger = trigger;
                r.LastOutcome = AutoLockOutcome.NoAnswer;
                r.LastDetail = null;
            }, ct);
            if (claimed) await runner.RunAsync(vehicle, trigger, ct);
        }
    }

    // The fixes the installed app sent for this car, and those of the Dawarich trackers linked to it.
    // Dawarich out of reach only leaves its phones out: the polls still lock the car.
    private async Task<IReadOnlyList<PhoneFix>> PhoneFixesAsync(
        IServiceProvider services, int vehicleId, DateTime from, DateTime to, CancellationToken ct)
    {
        var fixes = await services.GetRequiredService<IPhonePositionRepository>().GetFixesAsync(vehicleId, from, to, ct);
        if (!dawarich.Enabled) return fixes;

        var trackers = await services.GetRequiredService<IPhoneFusionRepository>().ListAsync(vehicleId, ct);
        if (trackers.Count == 0) return fixes;

        try
        {
            var linked = (await services.GetRequiredService<IDawarichClient>().GetPointsAsync(from, to, ct))
                .Where(f => trackers.Any(t => t.TrackerId == f.TrackerId));
            return [.. fixes, .. linked];
        }
        catch (Exception ex) when (ex is DawarichException or HttpRequestException)
        {
            logger.LogWarning("Walk-away locking could not read the phone's points from Dawarich: {Reason}", ex.Message);
            return fixes;
        }
    }
}
