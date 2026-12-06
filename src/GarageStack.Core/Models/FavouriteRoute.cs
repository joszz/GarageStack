namespace GarageStack.Core.Models;

/// <summary>
/// A drive the driver makes again and again, saved by its two ends: every trip that starts near
/// one and ends near the other is a run of it (<see cref="Helpers.FavouriteRouteRule"/>), so the
/// runs can be compared. Matched when asked for rather than stored on the trips, so moving a route's
/// ends, or joining, splitting and editing trips, never leaves a trip labelled wrong.
/// Kept per car, as home and work are.
/// </summary>
public class FavouriteRoute
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    /// <summary>What the driver calls it, such as "Home to the office".</summary>
    public string Name { get; set; } = "";

    public double StartLatitude { get; set; }
    public double StartLongitude { get; set; }
    public double EndLatitude { get; set; }
    public double EndLongitude { get; set; }

    /// <summary>How far from either end a trip may start or stop and still count, as for home and work.</summary>
    public int RadiusMeters { get; set; } = FavouriteRouteLimits.DefaultRadiusMeters;

    /// <summary>Whether the way back, from the end to the start, counts as a run too.</summary>
    public bool BothWays { get; set; } = true;

    /// <summary>
    /// Whether a run of it sends a notification once the trip is saved, with how long it took
    /// against the usual. Off until asked for: a push on every commute is not what saving a route asks.
    /// </summary>
    public bool Notify { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class FavouriteRouteLimits
{
    public const int NameMaxLength = 60;
    public const int MinRadiusMeters = CommutePlaceLimits.MinRadiusMeters;
    public const int MaxRadiusMeters = CommutePlaceLimits.MaxRadiusMeters;
    public const int DefaultRadiusMeters = CommutePlaceLimits.DefaultRadiusMeters;

    // The drives someone makes often enough to compare; more would make the dashboard's list a chore.
    public const int MaxPerVehicle = 20;
}
