using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

/// <summary>
/// A live trip link's one drive: the one under way when it was made, or the next, over once the
/// car parks after the link was made, and never past its expiry or a stop.
/// </summary>
public sealed class LiveTripTests
{
    private static readonly DateTime Made = new(2026, 12, 22, 17, 0, 0, DateTimeKind.Utc);

    private static LiveTripLink Link(DateTime? stoppedAt = null) =>
        new() { CreatedAt = Made, ExpiresAt = Made.AddHours(4), StoppedAt = stoppedAt };

    [Fact]
    public void MadeWhileParked_WaitsForTheDrive_ShowsIt_AndEndsWhenTheCarParks()
    {
        var parkedBefore = Made.AddHours(-2);

        Assert.Equal(LiveTripState.Waiting, LiveTrip.StateOf(Link(), Made.AddMinutes(5), parkedBefore, engineRunning: false));
        Assert.Equal(LiveTripState.Driving, LiveTrip.StateOf(Link(), Made.AddMinutes(20), parkedBefore, engineRunning: true));
        Assert.Equal(LiveTripState.Ended, LiveTrip.StateOf(Link(), Made.AddMinutes(60), Made.AddMinutes(50), engineRunning: false));
    }

    [Fact]
    public void MadeWhileDriving_ShowsTheDriveUnderWay()
    {
        Assert.Equal(LiveTripState.Driving, LiveTrip.StateOf(Link(), Made.AddMinutes(1), Made.AddMinutes(-30), engineRunning: true));
        // A car that never parked before counts as driving all the same.
        Assert.Equal(LiveTripState.Driving, LiveTrip.StateOf(Link(), Made.AddMinutes(1), null, engineRunning: true));
    }

    [Fact]
    public void ExpiredOrStopped_ShowsNothing_EvenWhileTheCarDrives()
    {
        Assert.Equal(LiveTripState.Ended, LiveTrip.StateOf(Link(), Made.AddHours(4), null, engineRunning: true));
        Assert.Equal(LiveTripState.Ended, LiveTrip.StateOf(Link(Made.AddMinutes(5)), Made.AddMinutes(6), null, engineRunning: true));
    }

    [Fact]
    public void TheTrail_StartsWhereTheLinkWasMade_AndKeepsTheNewestFixes()
    {
        var points = Enumerable.Range(-10, LiveTrip.MaxTrailPoints + 20)
            .Select(i => new TripPoint(Made.AddSeconds(i), 52 + i * 1e-4, 5, 50))
            .ToList();

        var trail = LiveTrip.Trail(points, Link());

        Assert.Equal(LiveTrip.MaxTrailPoints, trail.Count);
        Assert.Equal(points[^1], trail[^1]);
        Assert.All(trail, p => Assert.True(p.RecordedAt >= Made));
    }
}
