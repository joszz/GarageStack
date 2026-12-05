using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// When a trip is a run of a favourite route: it starts near one end and stops near the other, or
/// the other way round when the route counts both ways. Only the two ends count, as for a commute,
/// so the way the driver took in between is theirs to vary, and that is what the runs compare.
/// </summary>
public static class FavouriteRouteRule
{
    public static bool Matches(
        FavouriteRoute route, double startLatitude, double startLongitude, double endLatitude, double endLongitude)
    {
        bool AtStart(double latitude, double longitude) =>
            GeoHelper.IsWithin(route.StartLatitude, route.StartLongitude, route.RadiusMeters, latitude, longitude);
        bool AtEnd(double latitude, double longitude) =>
            GeoHelper.IsWithin(route.EndLatitude, route.EndLongitude, route.RadiusMeters, latitude, longitude);

        return (AtStart(startLatitude, startLongitude) && AtEnd(endLatitude, endLongitude))
            || (route.BothWays && AtEnd(startLatitude, startLongitude) && AtStart(endLatitude, endLongitude));
    }

    public static bool Matches(FavouriteRoute route, TripLogEntry trip) =>
        Matches(route, trip.StartLatitude, trip.StartLongitude, trip.EndLatitude, trip.EndLongitude);
}
