using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>What the car reported since a climate run started that bears on what it does next.</summary>
/// <param name="MovedSinceStart">The car reported a speed above zero after the run started: it is being driven.</param>
/// <param name="ClimateOn">The newest climate state the car reported in the current cycle, after it had settled.</param>
/// <param name="ClimateReportedAt">When the car reported <paramref name="ClimateOn"/>.</param>
public readonly record struct ClimateRunObservation(bool MovedSinceStart, bool? ClimateOn, DateTime? ClimateReportedAt)
{
    public static readonly ClimateRunObservation Nothing = new(false, null, null);
}

public enum ClimateRunAction
{
    /// <summary>Nothing to do yet.</summary>
    Wait,

    /// <summary>The cycle ran out: start climate again.</summary>
    Restart,

    /// <summary>Climate stops for good soon: tell the user, who can still extend it.</summary>
    NotifyEnding,

    /// <summary>The run is over, for <see cref="ClimateRunDecision.Reason"/>.</summary>
    End,
}

public readonly record struct ClimateRunDecision(ClimateRunAction Action, ClimateRunEnd? Reason = null)
{
    public static readonly ClimateRunDecision Wait = new(ClimateRunAction.Wait);
    public static readonly ClimateRunDecision Restart = new(ClimateRunAction.Restart);
    public static readonly ClimateRunDecision NotifyEnding = new(ClimateRunAction.NotifyEnding);
    public static ClimateRunDecision End(ClimateRunEnd reason) => new(ClimateRunAction.End, reason);
}

/// <summary>
/// Decides what a climate run does next. Both the Worker and demo mode's stand-in for it ask
/// here, so they cannot disagree about when a cycle is started again or a run ends.
/// </summary>
public static class ClimateRunPlanner
{
    /// <summary>
    /// A climate state reported this soon after a cycle started can still be the one from before
    /// it: the gateway's refresh after a command can read the car before it switched climate on.
    /// </summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Climate reported off this long before a cycle runs out is taken as switched off by someone,
    /// not as the car's own timer, whose clock need not match ours to the second.
    /// </summary>
    public static readonly TimeSpan EarlyOffMargin = TimeSpan.FromMinutes(1);

    /// <summary>When a reading of the climate state counts for <paramref name="run"/>'s current cycle.</summary>
    public static DateTime ClimateReadingsFrom(ClimateRun run) => run.CycleStartedAt + SettleTime;

    /// <summary>When <paramref name="run"/>'s current cycle is started again, if the run lasts that long.</summary>
    public static DateTime RestartAt(ClimateRun run) => run.CycleStartedAt + ClimateRunLimits.Cycle + ClimateRunLimits.RestartMargin;

    /// <summary>What <paramref name="run"/> does at <paramref name="nowUtc"/>, given what the car reported.</summary>
    public static ClimateRunDecision Next(ClimateRun run, DateTime nowUtc, ClimateRunObservation seen)
    {
        if (!run.IsActive) return ClimateRunDecision.Wait;
        if (seen.MovedSinceStart) return ClimateRunDecision.End(ClimateRunEnd.Driven);
        if (nowUtc >= run.Until) return ClimateRunDecision.End(ClimateRunEnd.Finished);
        if (SwitchedOffEarly(run, seen)) return ClimateRunDecision.End(ClimateRunEnd.SwitchedOff);

        // A cycle that would barely start is not worth waking the car for: the run just ends.
        if (nowUtc >= RestartAt(run) && run.Until - nowUtc >= ClimateRunLimits.MinLeftForRestart)
            return ClimateRunDecision.Restart;

        return run.EndingNotifiedAt is null && !RestartsBeforeTheEnd(run)
            && run.Until - nowUtc <= ClimateRunLimits.EndingNoticeLead
            ? ClimateRunDecision.NotifyEnding
            : ClimateRunDecision.Wait;
    }

    /// <summary>Whether another cycle starts before <paramref name="run"/> ends: then climate does not stop yet.</summary>
    public static bool RestartsBeforeTheEnd(ClimateRun run) =>
        RestartAt(run) <= run.Until - ClimateRunLimits.MinLeftForRestart;

    private static bool SwitchedOffEarly(ClimateRun run, ClimateRunObservation seen) =>
        seen is { ClimateOn: false, ClimateReportedAt: { } at }
        && at >= ClimateReadingsFrom(run)
        && at < run.CycleStartedAt + ClimateRunLimits.Cycle - EarlyOffMargin;

    /// <summary>
    /// When <paramref name="run"/> ends once extended by one step at <paramref name="nowUtc"/>: a
    /// step past its end, or past now when it already ended, but never more than the longest run
    /// from now.
    /// </summary>
    public static DateTime ExtendedUntil(ClimateRun run, DateTime nowUtc)
    {
        var from = run.Until > nowUtc ? run.Until : nowUtc;
        var extended = from.AddMinutes(ClimateRunLimits.StepMinutes);
        var longest = nowUtc.AddMinutes(ClimateRunLimits.MaxMinutes);
        return extended < longest ? extended : longest;
    }
}
