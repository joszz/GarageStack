using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>Where walk-away locking stands for a car right now.</summary>
public enum AutoLockState
{
    /// <summary>Switched off, or the car is not parked.</summary>
    Off,

    /// <summary>Parked and unlocked, but the driver may still be at the car.</summary>
    Waiting,

    /// <summary>A door, the boot or the bonnet is open: the car would not lock, and the open-door alert says so.</summary>
    Blocked,

    /// <summary>
    /// The polls would lock it, but a phone was last seen at the car: the driver is likely still
    /// in it, parked with the engine off.
    /// </summary>
    HeldByPhone,

    /// <summary>The car reports itself locked.</summary>
    Locked,

    /// <summary>A lock was already sent for this parking.</summary>
    Handled,

    /// <summary>Lock it now.</summary>
    Due,
}

/// <param name="State">Where it stands.</param>
/// <param name="Trigger">What told the driver had gone, when it is due.</param>
public readonly record struct AutoLockDecision(AutoLockState State, AutoLockTrigger? Trigger = null);

/// <summary>
/// Decides when a parked car left unlocked is locked by the Worker. The car reports no key, so the
/// driver having walked away is read from what is known: the gateway's polls since parking kept
/// showing the car unlocked (the rule the "left unlocked" alert uses, <see cref="ParkedProblem"/>),
/// or, when the rule asks for it, the phone that was at the car is now away from it. A phone last
/// seen at the car holds the lock back for a while, so a driver sitting in the parked car is not
/// locked in.
/// </summary>
public static class AutoLockPolicy
{
    /// <summary>A phone fix older than this says nothing about where the driver is now.</summary>
    public static readonly TimeSpan PhoneFixMaxAge = TimeSpan.FromMinutes(3);

    /// <summary>A fix from just before the engine stopped is still the phone in the car.</summary>
    public static readonly TimeSpan PhoneNearLeadTime = TimeSpan.FromMinutes(2);

    /// <summary>A fix less sure of itself than this cannot tell near from far.</summary>
    public const double PhoneMaxAccuracyMeters = 100;

    /// <summary>
    /// How long after parking the phone is watched for: walking away happens soon after parking,
    /// and a car left all day is not to be looked up in Dawarich every minute.
    /// </summary>
    public static readonly TimeSpan PhoneWindow = TimeSpan.FromHours(1);

    /// <summary>
    /// A phone whose newest fix is this close to the parked car counts as at the car. Tighter than
    /// the walk-away distance, so a phone in the house beside the car holds the lock less often.
    /// </summary>
    public const double PhoneAtCarMeters = 30;

    /// <summary>
    /// How long a phone last seen at the car holds the lock. A phone that keeps still mostly stops
    /// sending fixes, so its newest one may be minutes old while the driver still sits in the car;
    /// past this a silent phone no longer holds, and the polls lock the car.
    /// </summary>
    public static readonly TimeSpan PhoneHoldMaxAge = TimeSpan.FromMinutes(15);

    /// <summary>
    /// How long the installed app's own fixes hold the lock. On screen it sends one a minute even
    /// standing still, so a few minutes without one means it was closed, likely as the driver left.
    /// </summary>
    public static readonly TimeSpan AppHoldMaxAge = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Whether the phone's fixes could change the decision: make a lock due that the polls alone did
    /// not, or hold back one they did. The rule watches the phone, and the car is parked unlocked and
    /// closed, within <see cref="PhoneWindow"/>.
    /// </summary>
    public static bool WantsPhone(Vehicle vehicle, AutoLockDecision withoutPhone, DateTime now) =>
        withoutPhone.State is AutoLockState.Waiting or AutoLockState.Due && vehicle.AutoLock is { UsePhone: true }
        && vehicle.LastParkedAt is { } parkedAt && now - parkedAt <= PhoneWindow;

    /// <param name="vehicle">The car, with its <see cref="Vehicle.AutoLock"/> rule.</param>
    /// <param name="engineRunning">Whether the engine runs, from the newest snapshot.</param>
    /// <param name="newestFirst">The car's status polls, newest first.</param>
    /// <param name="phoneFixes">The phone's fixes since about when it parked; empty when the rule does not use the phone.</param>
    /// <param name="now">The current time.</param>
    public static AutoLockDecision Evaluate(
        Vehicle vehicle, bool? engineRunning, IReadOnlyList<StatusReading> newestFirst, IReadOnlyList<PhoneFix> phoneFixes,
        DateTime now)
    {
        if (vehicle.AutoLock is not { Enabled: true } rule || vehicle.LastParkedAt is not { } parkedAt || engineRunning != false)
            return new(AutoLockState.Off);
        if (rule.HandledParkedAt == parkedAt) return new(AutoLockState.Handled);

        // Only polls since parking: one from the drive says nothing about a driver walking away,
        // and would let the five minutes of polls start before the car even stopped.
        var sinceParking = newestFirst.Where(r => r.ArrivedAt >= parkedAt).ToList();
        if (sinceParking.Count == 0) return new(AutoLockState.Waiting);

        var newest = sinceParking[0].State;
        if (newest.IsLocked == true) return new(AutoLockState.Locked);
        if (newest.IsLocked != false) return new(AutoLockState.Waiting);
        if (HasOpening(newest)) return new(AutoLockState.Blocked);
        if (now - parkedAt < TimeSpan.FromMinutes(rule.DelayMinutes)) return new(AutoLockState.Waiting);

        // Someone still at the car outweighs both: a second phone walking off is a passenger leaving.
        var watchPhone = rule.UsePhone && now - parkedAt <= PhoneWindow;
        var fixes = watchPhone ? UsableFixes(parkedAt, phoneFixes, now) : [];
        if (watchPhone && PhoneAtCar(vehicle, fixes, now)) return new(AutoLockState.HeldByPhone);

        if (ParkedProblem.Persists(sinceParking, s => s.IsLocked is false))
            return new(AutoLockState.Due, AutoLockTrigger.Polls);
        if (watchPhone && PhoneWalkedAway(vehicle, rule, fixes, now))
            return new(AutoLockState.Due, AutoLockTrigger.Phone);

        return new(AutoLockState.Waiting);
    }

    /// <summary>
    /// Whether the "left unlocked" alert is held back because walk-away locking deals with it: the
    /// car is about to be locked, or was, and the newest poll is from before the lock. A lock that
    /// failed sends that alert itself, and a car unlocked again after the lock is warned about.
    /// </summary>
    public static bool HoldsUnlockedAlert(Vehicle vehicle, IReadOnlyList<StatusReading> newestFirst)
    {
        if (vehicle.AutoLock is not { Enabled: true } rule || vehicle.LastParkedAt is not { } parkedAt || newestFirst.Count == 0)
            return false;

        var newest = newestFirst[0];
        if (rule.HandledParkedAt != parkedAt) return !HasOpening(newest.State);

        return rule.LastOutcome == AutoLockOutcome.Locked && rule.LastRunAt is { } ranAt && newest.ArrivedAt <= ranAt;
    }

    /// <summary>Whether a door, the boot or the bonnet is open: the car will not lock like that.</summary>
    public static bool HasOpening(TelemetrySnapshot s) =>
        s.DriverDoorOpen == true || s.PassengerDoorOpen == true || s.RearLeftDoorOpen == true
        || s.RearRightDoorOpen == true || s.TrunkOpen == true || s.BonnetOpen == true;

    // Each phone's fixes from about when the car parked until now, oldest first, leaving out those
    // too vague to tell near from far.
    private static List<List<PhoneFix>> UsableFixes(DateTime parkedAt, IReadOnlyList<PhoneFix> fixes, DateTime now) =>
        [.. fixes
            .Where(f => f.RecordedAt >= parkedAt - PhoneNearLeadTime && f.RecordedAt <= now
                && (f.AccuracyM ?? 0) <= PhoneMaxAccuracyMeters)
            .GroupBy(f => f.TrackerId ?? "")
            .Select(phone => phone.OrderBy(f => f.RecordedAt).ToList())];

    private static double MetersAway(Vehicle vehicle, PhoneFix fix) =>
        GeoHelper.Haversine(vehicle.ParkedLatitude!.Value, vehicle.ParkedLongitude!.Value, fix.Latitude, fix.Longitude) * 1000;

    private static bool HasParkedSpot(Vehicle vehicle) => vehicle is { ParkedLatitude: not null, ParkedLongitude: not null };

    // A phone whose newest fix, not too old, is at the parked car: the driver may be sitting in it.
    private static bool PhoneAtCar(Vehicle vehicle, List<List<PhoneFix>> phones, DateTime now) =>
        HasParkedSpot(vehicle) && phones.Any(oldestFirst => oldestFirst[^1] is var newest
            && now - newest.RecordedAt <= HoldMaxAge(newest) && MetersAway(vehicle, newest) <= PhoneAtCarMeters);

    private static TimeSpan HoldMaxAge(PhoneFix fix) =>
        fix.TrackerId?.StartsWith(PhonePosition.TrackerPrefix, StringComparison.Ordinal) == true ? AppHoldMaxAge : PhoneHoldMaxAge;

    // A phone seen at the car since it parked whose newest fix, a recent one, is well away from it.
    // Near first and then far, so a phone that stayed at home while someone else drove never locks
    // the car; the newest fix, so a driver who walked off and came back is at the car again.
    private static bool PhoneWalkedAway(Vehicle vehicle, AutoLockRule rule, List<List<PhoneFix>> phones, DateTime now) =>
        HasParkedSpot(vehicle) && phones.Any(oldestFirst => oldestFirst[^1] is var newest
            && now - newest.RecordedAt <= PhoneFixMaxAge
            && MetersAway(vehicle, newest) - (newest.AccuracyM ?? 0) > rule.PhoneDistanceMeters
            && oldestFirst.Any(f => MetersAway(vehicle, f) <= rule.PhoneDistanceMeters));
}
