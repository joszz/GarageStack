using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// The purpose a trip gets by itself. A trip between home and a work place, either way round, is a
/// commute. Failing that, a trip that ends at another place the driver saved takes that place's
/// purpose, and one that starts at such a place and ends nowhere known takes the start's. Only the
/// two ends count, so a stop on the way (home, bakery, work) makes two trips, neither a commute.
/// </summary>
public static class CommuteRule
{
    public static bool IsCommute(
        double startLatitude, double startLongitude, double endLatitude, double endLongitude,
        IReadOnlyList<CommutePlace> places)
    {
        bool At(CommutePlaceKind kind, double latitude, double longitude) =>
            places.Any(p => p.Kind == kind && IsWithin(p, latitude, longitude));

        return (At(CommutePlaceKind.Home, startLatitude, startLongitude) && At(CommutePlaceKind.Work, endLatitude, endLongitude))
            || (At(CommutePlaceKind.Work, startLatitude, startLongitude) && At(CommutePlaceKind.Home, endLatitude, endLongitude));
    }

    /// <summary>
    /// The purpose an automatic label gives a trip: commute between home and work, else the
    /// purpose of the other place it ends at, else of the one it starts at, or none at all.
    /// </summary>
    public static TripPurpose? AutomaticPurpose(
        double startLatitude, double startLongitude, double endLatitude, double endLongitude,
        IReadOnlyList<CommutePlace> places) =>
        IsCommute(startLatitude, startLongitude, endLatitude, endLongitude, places)
            ? TripPurpose.Commute
            : PurposeAt(endLatitude, endLongitude, places) ?? PurposeAt(startLatitude, startLongitude, places);

    /// <summary>
    /// The purpose of the other place a point lies within, the nearest when places overlap, or
    /// null when it is at none, or at one without a purpose.
    /// </summary>
    public static TripPurpose? PurposeAt(double latitude, double longitude, IReadOnlyList<CommutePlace> places) =>
        places
            .Where(p => p is { Kind: CommutePlaceKind.Other, Purpose: not null } && IsWithin(p, latitude, longitude))
            .OrderBy(p => GeoHelper.Haversine(p.Latitude, p.Longitude, latitude, longitude))
            .ThenBy(p => p.Id)
            .Select(p => p.Purpose)
            .FirstOrDefault();

    public static bool IsWithin(CommutePlace place, double latitude, double longitude) =>
        GeoHelper.IsWithin(place.Latitude, place.Longitude, place.RadiusMeters, latitude, longitude);
}
