using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Whether a trip was driven with none of the car's drivers on board: no driver's phone travelled
/// in it, and every driver has a phone that reported from somewhere else while it drove. A phone
/// that said nothing during the trip may have been in the car, switched off or out of the app, so
/// a driver without a word from their phones keeps the warning back.
/// </summary>
public static class DrivenWithoutKnownPhone
{
    /// <summary>
    /// A trip that ended longer ago than this is history by the time its phones are read, as when
    /// a newly linked phone's past trips are fused: no warning for it.
    /// </summary>
    public static readonly TimeSpan RecentEnough = TimeSpan.FromHours(6);

    /// <summary>Whether <paramref name="result"/>, a trip's fusion, says it was driven without the drivers.</summary>
    public static bool IsDue(IReadOnlyList<VehicleDriver> drivers, PhoneFusionResult result)
    {
        if (result.Outcome is PhoneFusionOutcome.Failed or PhoneFusionOutcome.Pending) return false;
        var known = drivers.Where(d => d.TrackerIds.Count > 0).ToList();
        if (known.Count == 0) return false;
        if (known.Any(d => d.TrackerIds.Intersect(result.MatchedTrackerIds, StringComparer.Ordinal).Any())) return false;
        return known.All(d => d.TrackerIds.Intersect(result.AwayTrackerIds, StringComparer.Ordinal).Any());
    }

    /// <summary>Whether a trip that ended at <paramref name="endedAtUtc"/> is recent enough to warn about.</summary>
    public static bool IsRecent(DateTime endedAtUtc, DateTime nowUtc) => nowUtc - endedAtUtc <= RecentEnough;
}
