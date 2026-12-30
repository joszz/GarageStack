namespace GarageStack.Core.Models;

/// <summary>A place the car went to, with what its visits add up to (<see cref="Helpers.VisitedPlaces"/>).</summary>
/// <param name="LatestTripId">The trip that last ended here. Any trip that did names the place when its visits are asked for.</param>
/// <param name="Latitude">The saved place's own pin, or else where the car first stopped here.</param>
/// <param name="Longitude">Goes with <paramref name="Latitude"/>.</param>
/// <param name="Saved">The saved place this is, or null for a spot nobody saved.</param>
/// <param name="Address">The address most of the visits ended at, or null when none was looked up yet.</param>
/// <param name="Visits">How many trips ended here.</param>
/// <param name="LastVisitAt">When the car last arrived.</param>
/// <param name="TypicalStayMinutes">The middle one of the stays known, or null when none is.</param>
public sealed record VisitedPlace(
    long LatestTripId,
    double Latitude,
    double Longitude,
    SavedPlaceName? Saved,
    PlaceAddress? Address,
    int Visits,
    DateTime LastVisitAt,
    double? TypicalStayMinutes);

/// <summary>Which saved place a visited one is, and what it is called: home and work may go without a label.</summary>
public sealed record SavedPlaceName(int Id, CommutePlaceKind Kind, string? Label);

/// <summary>One visit to a place: the trip that ended there.</summary>
/// <param name="TripId">The trip, as the trip log knows it.</param>
/// <param name="StartedAt">When the trip there left.</param>
/// <param name="ArrivedAt">When it arrived.</param>
/// <param name="StayMinutes">How long the car stood there, or null when that is not known: it is still there, or no poll saw it come or go.</param>
/// <param name="DistanceKm">How far the trip there was, as the trip log counts it.</param>
public sealed record PlaceVisit(
    long TripId,
    DateTime StartedAt,
    DateTime ArrivedAt,
    double? StayMinutes,
    double DistanceKm);
