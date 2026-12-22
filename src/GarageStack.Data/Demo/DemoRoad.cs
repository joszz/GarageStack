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
    // How far before and after a fix the car takes to turn from one stretch's way to the next, as a
    // car on a road does, rather than all at once at the fix. Shorter where a stretch is short, so
    // the turns at its two ends never overlap.
    private const double TurnKm = 0.025;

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
            var length = Length(road, i);
            var last = i == road.Count - 1;
            if (travelled + length >= km || last)
            {
                var share = length > 0 ? Math.Clamp((km - travelled) / length, 0, 1) : 0;
                return new(
                    from.Lat + (to.Lat - from.Lat) * share,
                    from.Lon + (to.Lon - from.Lon) * share,
                    Heading(road, i, length * share),
                    from.SpeedKmh + (to.SpeedKmh - from.SpeedKmh) * share,
                    travelled + length * share);
            }
            travelled += length;
        }
        throw new InvalidOperationException("Unreachable: the loop returns on the road's last stretch.");
    }

    // The way the car faces `along` km into stretch `i` (from fix i - 1 to fix i): the stretch's own
    // way, turning towards the next stretch's near its end and still turning from the one before
    // near its start. At a fix it faces halfway between the two.
    private static double Heading(IReadOnlyList<(double Lat, double Lon, double SpeedKmh)> road, int i, double along)
    {
        var length = Length(road, i);
        var way = Way(road, i);
        if (i + 1 < road.Count)
        {
            var turn = Math.Min(TurnKm, Math.Min(length, Length(road, i + 1)) / 2);
            var left = length - along;
            if (turn > 0 && left < turn) return Blend(way, Way(road, i + 1), (turn - left) / (2 * turn));
        }
        if (i > 1)
        {
            var turn = Math.Min(TurnKm, Math.Min(Length(road, i - 1), length) / 2);
            if (turn > 0 && along < turn) return Blend(Way(road, i - 1), way, (turn + along) / (2 * turn));
        }
        return way;
    }

    private static double Length(IReadOnlyList<(double Lat, double Lon, double SpeedKmh)> road, int i) =>
        GeoHelper.Haversine(road[i - 1].Lat, road[i - 1].Lon, road[i].Lat, road[i].Lon);

    private static double Way(IReadOnlyList<(double Lat, double Lon, double SpeedKmh)> road, int i) =>
        Bearing(road[i - 1].Lat, road[i - 1].Lon, road[i].Lat, road[i].Lon);

    // A share of the way from one heading to another, the short way round: from 350 to 10 degrees
    // through 0, not back through 180.
    private static double Blend(double from, double to, double share)
    {
        var turn = (to - from + 540) % 360 - 180;
        return (from + turn * share + 360) % 360;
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
