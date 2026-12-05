namespace GarageStack.Core.Helpers;

public static class GeoHelper
{
    private const double EarthRadiusKm = 6371.0;

    /// <summary>Great-circle distance between two lat/lng points, in kilometres.</summary>
    public static double Haversine(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = (lat2 - lat1) * Math.PI / 180;
        var dLon = (lon2 - lon1) * Math.PI / 180;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return EarthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    /// <summary>Whether a point lies within <paramref name="radiusMeters"/> of a centre.</summary>
    public static bool IsWithin(double centreLatitude, double centreLongitude, int radiusMeters, double latitude, double longitude) =>
        Haversine(centreLatitude, centreLongitude, latitude, longitude) * 1000 <= radiusMeters;

    /// <summary>
    /// A box around a centre that holds every point within <paramref name="radiusMeters"/> of it, a
    /// little more at the corners: cheap for a database to filter on before the exact check.
    /// </summary>
    public static (double MinLatitude, double MaxLatitude, double MinLongitude, double MaxLongitude) BoundingBox(
        double latitude, double longitude, int radiusMeters)
    {
        var radiusKm = radiusMeters / 1000.0;
        var latitudeDegrees = radiusKm / (EarthRadiusKm * Math.PI / 180);
        // Degrees of longitude shrink towards the poles; near one, take every longitude.
        var cos = Math.Cos(latitude * Math.PI / 180);
        var longitudeDegrees = cos < 0.01 ? 180 : latitudeDegrees / cos;
        return (latitude - latitudeDegrees, latitude + latitudeDegrees, longitude - longitudeDegrees, longitude + longitudeDegrees);
    }
}
