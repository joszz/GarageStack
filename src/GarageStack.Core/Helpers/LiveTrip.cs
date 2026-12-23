using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>Where a live trip link is in its one drive.</summary>
public enum LiveTripState
{
    /// <summary>The car has not driven off since the link was made.</summary>
    Waiting,

    /// <summary>The car is driving: the link shows where.</summary>
    Driving,

    /// <summary>The drive is over, or the link expired or was stopped. It shows nothing more.</summary>
    Ended,
}

/// <summary>
/// What a <see cref="LiveTripLink"/> shows, worked out each time from the car's own state rather
/// than kept: the drive it belongs to is the one under way when it was made, or else the next one,
/// and it is over once the car parked after the link was made.
/// </summary>
public static class LiveTrip
{
    /// <summary>The most fixes of the drive a link hands out, newest kept.</summary>
    public const int MaxTrailPoints = 1000;

    /// <summary>
    /// The link's state at <paramref name="now"/>. <paramref name="lastParkedAt"/> is when the car
    /// last switched off (<see cref="Vehicle.LastParkedAt"/>), <paramref name="engineRunning"/> what
    /// its newest reading says.
    /// </summary>
    public static LiveTripState StateOf(LiveTripLink link, DateTime now, DateTime? lastParkedAt, bool? engineRunning)
    {
        if (link.StoppedAt is not null || now >= link.ExpiresAt) return LiveTripState.Ended;
        if (lastParkedAt > link.CreatedAt) return LiveTripState.Ended;
        return engineRunning == true ? LiveTripState.Driving : LiveTripState.Waiting;
    }

    /// <summary>
    /// The part of the drive a link may show: the fixes from the moment it was made, so a link made
    /// half way does not give away where the drive began. At most <see cref="MaxTrailPoints"/>.
    /// </summary>
    public static IReadOnlyList<TripPoint> Trail(IReadOnlyList<TripPoint> points, LiveTripLink link) =>
        [.. points.Where(p => p.RecordedAt >= link.CreatedAt).TakeLast(MaxTrailPoints)];
}
