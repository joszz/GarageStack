using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// The purpose a trip gets by itself. A trip between home and a work place, either way round, is a
/// commute. Failing that, the nearest saved place the trip ends within decides: another place the
/// driver saved gives its purpose, and a trip that ends at no saved place stays unlabelled. Only
/// when it ends at home or a work place does the start count: a trip that starts at another place
/// takes its purpose, the way back from Mum's house. Only the two ends count, so a stop on the way
/// (home, bakery, work) makes two trips, neither a commute.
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
    /// purpose of the nearest place it ends within when that is another place, else, when it ends
    /// at home or work, the purpose of the nearest place it starts within when that is another
    /// place, or none at all.
    /// </summary>
    public static TripPurpose? AutomaticPurpose(
        double startLatitude, double startLongitude, double endLatitude, double endLongitude,
        IReadOnlyList<CommutePlace> places)
    {
        if (IsCommute(startLatitude, startLongitude, endLatitude, endLongitude, places))
        {
            return TripPurpose.Commute;
        }

        var end = NearestPlace(endLatitude, endLongitude, places);

        return end switch
        {
            null => null,
            { Kind: CommutePlaceKind.Other } => end.Purpose,
            _ => NearestPlace(startLatitude, startLongitude, places) is { Kind: CommutePlaceKind.Other } start ? start.Purpose : null,
        };
    }

    /// <summary>
    /// The nearest saved place of any kind a point lies within, the oldest when two are as near, or
    /// null when it is at none. Home and work take part, so an other place whose circle overlaps
    /// home does not claim what happens at home.
    /// </summary>
    public static CommutePlace? NearestPlace(double latitude, double longitude, IReadOnlyList<CommutePlace> places) =>
        places
            .Where(p => IsWithin(p, latitude, longitude))
            .OrderBy(p => GeoHelper.Haversine(p.Latitude, p.Longitude, latitude, longitude))
            .ThenBy(p => p.Id)
            .FirstOrDefault();

    public static bool IsWithin(CommutePlace place, double latitude, double longitude) =>
        GeoHelper.IsWithin(place.Latitude, place.Longitude, place.RadiusMeters, latitude, longitude);
}
