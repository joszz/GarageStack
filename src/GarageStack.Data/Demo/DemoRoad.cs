using GarageStack.Core.Helpers;

namespace GarageStack.Data.Demo;

/// <summary>Where a demo car is a given distance along a road, and how it drives there.</summary>
/// <param name="Latitude">Where the car is.</param>
/// <param name="Longitude">Where the car is.</param>
/// <param name="Heading">The way the car faces, in degrees clockwise from north.</param>
/// <param name="SpeedKmh">How fast the car goes there, between the speeds of the fixes either side.</param>
/// <param name="Km">How far along the road the car got: the distance asked for, or the road's length when that is shorter.</param>
internal sealed record DemoRoadPosition(double Latitude, double Longitude, double Heading, double SpeedKmh, double Km);

/// <summary>
/// A demo car's way along a road of fixes (latitude, longitude, speed in km/h), so the Demo Controls
/// can drive it on and the dashboard shows it moving the way a car on the road does.
/// </summary>
internal static class DemoRoad
{
    /// <summary>
    /// Where the car is <paramref name="km"/> along the road: past its end it stays at the end, before
    /// its start at the start. A road needs two fixes or more.
    /// </summary>
    public static DemoRoadPosition At(IReadOnlyList<(double Lat, double Lon, double SpeedKmh)> road, double km)
    {
        if (road.Count < 2) throw new ArgumentException("A road needs two fixes or more.", nameof(road));

        var travelled = 0.0;
        for (var i = 1; i < road.Count; i++)
        {
            var (from, to) = (road[i - 1], road[i]);
            var length = GeoHelper.Haversine(from.Lat, from.Lon, to.Lat, to.Lon);
            var last = i == road.Count - 1;
            if (travelled + length >= km || last)
            {
                var share = length > 0 ? Math.Clamp((km - travelled) / length, 0, 1) : 0;
                return new(
                    from.Lat + (to.Lat - from.Lat) * share,
                    from.Lon + (to.Lon - from.Lon) * share,
                    Bearing(from.Lat, from.Lon, to.Lat, to.Lon),
                    from.SpeedKmh + (to.SpeedKmh - from.SpeedKmh) * share,
                    travelled + length * share);
            }
            travelled += length;
        }
        throw new InvalidOperationException("Unreachable: the loop returns on the road's last stretch.");
    }

    // The initial great-circle bearing from one point to the next, 0 to 360 degrees.
    private static double Bearing(double lat1, double lon1, double lat2, double lon2)
    {
        var (phi1, phi2) = (lat1 * Math.PI / 180, lat2 * Math.PI / 180);
        var deltaLon = (lon2 - lon1) * Math.PI / 180;
        var y = Math.Sin(deltaLon) * Math.Cos(phi2);
        var x = Math.Cos(phi1) * Math.Sin(phi2) - Math.Sin(phi1) * Math.Cos(phi2) * Math.Cos(deltaLon);
        return (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
    }
}
