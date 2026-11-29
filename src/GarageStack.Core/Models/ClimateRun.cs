using System.Text.Json.Serialization;

namespace GarageStack.Core.Models;

/// <summary>
/// Climate kept on for longer than the car's own 10 minutes. The car switches remote climate off
/// after 10 minutes and the SAIC API takes no duration, so the Worker starts it again each time
/// a cycle runs out, until <see cref="Until"/>. One row per car: a new run replaces the last one,
/// which stays readable after it ended so the page can say why.
/// </summary>
public class ClimateRun
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    /// <summary>The mode each restart sends again.</summary>
    public ClimateScheduleMode Mode { get; set; }

    public DateTime StartedAt { get; set; }

    /// <summary>When the run ends; no cycle starts after it.</summary>
    public DateTime Until { get; set; }

    /// <summary>When the car last started climate for this run: the start, or the last restart.</summary>
    public DateTime CycleStartedAt { get; set; }

    /// <summary>How many times climate was started again.</summary>
    public int Restarts { get; set; }

    /// <summary>
    /// When the user was told climate stops soon, with the chance to extend it; cleared by an
    /// extension, so the new end is announced too.
    /// </summary>
    public DateTime? EndingNotifiedAt { get; set; }

    /// <summary>When the run ended, or null while it goes on.</summary>
    public DateTime? EndedAt { get; set; }

    public ClimateRunEnd? EndReason { get; set; }

    /// <summary>The gateway's reason when a restart was refused, as it gave it.</summary>
    public string? EndDetail { get; set; }

    /// <summary>
    /// Bumped on every save. The Api (start, extend, stop) and the Worker (restarts, ends) both
    /// write a run, and this keeps either from overwriting the other unseen.
    /// </summary>
    public int Version { get; set; }

    public bool IsActive => EndedAt is null;
}

/// <summary>Why a climate run ended.</summary>
[JsonConverter(typeof(ClimateRunEndJsonConverter))]
public enum ClimateRunEnd
{
    /// <summary>It ran for as long as was asked.</summary>
    [JsonStringEnumMemberName("finished")]
    Finished,

    /// <summary>Climate was switched off in GarageStack.</summary>
    [JsonStringEnumMemberName("stopped")]
    Stopped,

    /// <summary>The car reported climate off before a cycle ran out: switched off elsewhere, such as the MG app.</summary>
    [JsonStringEnumMemberName("switchedOff")]
    SwitchedOff,

    /// <summary>The car was driven.</summary>
    [JsonStringEnumMemberName("driven")]
    Driven,

    /// <summary>The car refused to start climate again.</summary>
    [JsonStringEnumMemberName("restartFailed")]
    RestartFailed,

    /// <summary>No answer came to starting climate again.</summary>
    [JsonStringEnumMemberName("restartUnanswered")]
    RestartUnanswered,
}

public sealed class ClimateRunEndJsonConverter()
    : JsonStringEnumConverter<ClimateRunEnd>(namingPolicy: null, allowIntegerValues: false);

public static class ClimateRunLimits
{
    /// <summary>A run is a whole number of the car's own cycles.</summary>
    public const int StepMinutes = 10;
    public const int MinMinutes = 10;
    public const int MaxMinutes = 40;

    /// <summary>How long the car keeps remote climate on by itself.</summary>
    public static readonly TimeSpan Cycle = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long after a cycle runs out climate is started again: long enough for the car to have
    /// switched it off, so the start is not taken for one that is already running.
    /// </summary>
    public static readonly TimeSpan RestartMargin = TimeSpan.FromSeconds(15);

    /// <summary>Less than this left before the run ends, and no new cycle is started for it.</summary>
    public static readonly TimeSpan MinLeftForRestart = TimeSpan.FromMinutes(1);

    /// <summary>How long before climate stops for good the user is told, with the chance to extend it.</summary>
    public static readonly TimeSpan EndingNoticeLead = TimeSpan.FromMinutes(2);

    /// <summary>The gateway's own cap on a failure's detail (GatewayCommandResult).</summary>
    public const int DetailMaxLength = 300;

    /// <summary>Whether a run can be <paramref name="minutes"/> long.</summary>
    public static bool IsValidMinutes(double minutes) =>
        minutes is >= MinMinutes and <= MaxMinutes && minutes % StepMinutes == 0;
}
