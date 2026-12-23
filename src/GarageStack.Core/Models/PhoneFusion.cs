namespace GarageStack.Core.Models;

public sealed record PhoneFix(
    DateTime RecordedAt, double Latitude, double Longitude, double? AccuracyM, double? SpeedKmh, string? TrackerId);

/// <summary>A tracker observed in Dawarich, without any of its positions.</summary>
public sealed record PhoneTracker(string TrackerId, DateTimeOffset LastSeenAt);

public enum PhoneFusionOutcome { Pending, Fused, NoMatch, NotLinked, Failed }

/// <summary>
/// The trip's points after fusion and how it went. <see cref="MatchedTrackerIds"/> holds every
/// phone that travelled in the car, whether or not its points were added: who was on board.
/// <see cref="AwayTrackerIds"/> holds the phones that reported from somewhere else while the car
/// drove: who was not.
/// </summary>
public sealed record PhoneFusionResult(IReadOnlyList<TripPoint> Points, PhoneFusionOutcome Outcome)
{
    public IReadOnlyList<string> MatchedTrackerIds { get; init; } = [];

    public IReadOnlyList<string> AwayTrackerIds { get; init; } = [];
}

public class VehiclePhoneTracker
{
    public const int MaxTrackerLength = 200;
    public const int MaxTrackers = 10;
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;
    public string TrackerId { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class PhoneBackfillRequest
{
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;
    public DateTime From { get; set; }
    public DateTime Until { get; set; }
    public long AfterTripId { get; set; }
}
