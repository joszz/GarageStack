using System.Text.Json;
using System.Text.Json.Serialization;

namespace GarageStack.Core.Models;

/// <summary>
/// Walk-away locking for one car: when it is parked and left unlocked, the Worker locks it. The car
/// reports no key, so walking away is read from the gateway's polls (still unlocked for a while),
/// and from the phone moving away from the car when <see cref="UsePhone"/> is on. One row per car,
/// made on the first save; no row is switched off. See <see cref="Helpers.AutoLockPolicy"/>.
/// </summary>
public class AutoLockRule
{
    public int VehicleId { get; set; }

    public bool Enabled { get; set; }

    /// <summary>
    /// How long after parking it waits at least, in minutes. The polls alone already take five
    /// minutes; this holds a lock the phone would send sooner, or waits longer than the polls.
    /// </summary>
    public int DelayMinutes { get; set; }

    /// <summary>Also lock as soon as the phone is seen moving away from the parked car.</summary>
    public bool UsePhone { get; set; }

    /// <summary>How far the phone has to be from the parked car to count as gone, in metres.</summary>
    public int PhoneDistanceMeters { get; set; } = AutoLockLimits.DefaultPhoneDistanceMeters;

    /// <summary>
    /// The parking (<see cref="Vehicle.LastParkedAt"/>) the last lock was sent for: one lock per
    /// parking, and claimed before it is sent, so a restarting Worker never sends it twice.
    /// </summary>
    public DateTime? HandledParkedAt { get; set; }

    public DateTime? LastRunAt { get; set; }

    public AutoLockOutcome? LastOutcome { get; set; }

    /// <summary>What locked it on the last run: the polls, or the phone.</summary>
    public AutoLockTrigger? LastTrigger { get; set; }

    /// <summary>The gateway's reason when the last lock failed, as it gave it.</summary>
    public string? LastDetail { get; set; }

    /// <summary>
    /// Bumped on every save. The Api (settings) and the Worker (claiming a lock, recording how it
    /// went) both write the row, and this keeps either from overwriting the other unseen.
    /// </summary>
    public int Version { get; set; }
}

/// <summary>How the last automatic lock went.</summary>
[JsonConverter(typeof(AutoLockOutcomeJsonConverter))]
public enum AutoLockOutcome
{
    /// <summary>The car confirmed it locked.</summary>
    Locked,

    /// <summary>The car refused the lock.</summary>
    Failed,

    /// <summary>No answer came, or the Worker stopped before one did.</summary>
    NoAnswer,
}

/// <summary>What told the Worker the driver had walked away.</summary>
[JsonConverter(typeof(AutoLockTriggerJsonConverter))]
public enum AutoLockTrigger
{
    /// <summary>The gateway's polls kept showing the car unlocked.</summary>
    Polls,

    /// <summary>The phone moved away from the parked car.</summary>
    Phone,
}

// By name only (locked, noAnswer, polls), as the page reads them.
public sealed class AutoLockOutcomeJsonConverter()
    : JsonStringEnumConverter<AutoLockOutcome>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

public sealed class AutoLockTriggerJsonConverter()
    : JsonStringEnumConverter<AutoLockTrigger>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

public static class AutoLockLimits
{
    public const int MinDelayMinutes = 0;
    public const int MaxDelayMinutes = 60;
    public const int MinPhoneDistanceMeters = 50;
    public const int MaxPhoneDistanceMeters = 1000;
    public const int DefaultPhoneDistanceMeters = 150;
    public const int DetailMaxLength = 500;
}
