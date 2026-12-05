using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class FavouriteRouteTests
{
    private static readonly DateTime T0 = new(2026, 3, 2, 7, 30, 0, DateTimeKind.Utc);

    // Home in Amsterdam, the office in Utrecht.
    private static FavouriteRoute Route(bool bothWays = true, int radius = 250) => new()
    {
        Name = "Home to the office",
        StartLatitude = 52.3676,
        StartLongitude = 4.9041,
        EndLatitude = 52.0907,
        EndLongitude = 5.1215,
        RadiusMeters = radius,
        BothWays = bothWays,
    };

    private static TripLogEntry Run(long id, int startMinute, int minutes, double km = 45,
        double? counter = null, double? odometerStart = null, double? odometerEnd = null) => new(
        id, T0.AddMinutes(startMinute), T0.AddMinutes(startMinute + minutes), km,
        52.3676, 4.9041, 52.0907, 5.1215, odometerStart, odometerEnd, null, null, null, null,
        CounterUsed: counter);

    [Fact]
    public void ATripBetweenTheEnds_IsARun_EitherWayWhenTheRouteCountsBoth()
    {
        Assert.True(FavouriteRouteRule.Matches(Route(), 52.3676, 4.9041, 52.0907, 5.1215));
        Assert.True(FavouriteRouteRule.Matches(Route(), 52.0907, 5.1215, 52.3676, 4.9041));
        Assert.False(FavouriteRouteRule.Matches(Route(bothWays: false), 52.0907, 5.1215, 52.3676, 4.9041));
    }

    [Fact]
    public void ATripThatStopsOutsideTheRadius_IsNoRun()
    {
        // About 330 m north of the office.
        Assert.False(FavouriteRouteRule.Matches(Route(radius: 250), 52.3676, 4.9041, 52.0937, 5.1215));
        Assert.True(FavouriteRouteRule.Matches(Route(radius: 500), 52.3676, 4.9041, 52.0937, 5.1215));
        // Home to somewhere else entirely.
        Assert.False(FavouriteRouteRule.Matches(Route(), 52.3676, 4.9041, 52.3871, 4.6458));
    }

    [Theory]
    [InlineData(52.3676, 4.9041, 250)]
    [InlineData(0.0, 0.0, 1000)]
    [InlineData(-33.8688, 151.2093, 50)]
    public void TheBoundingBox_HoldsEveryPointOnTheCircle(double latitude, double longitude, int radius)
    {
        var box = GeoHelper.BoundingBox(latitude, longitude, radius);
        // A point just inside the radius, each way round the compass.
        for (var bearing = 0; bearing < 360; bearing += 15)
        {
            var (lat, lon) = Offset(latitude, longitude, radius * 0.999, bearing);
            Assert.True(GeoHelper.IsWithin(latitude, longitude, radius, lat, lon));
            Assert.InRange(lat, box.MinLatitude, box.MaxLatitude);
            Assert.InRange(lon, box.MinLongitude, box.MaxLongitude);
        }
    }

    [Fact]
    public void WithoutRuns_EveryFigureIsUnknown()
    {
        var summary = RouteRunSummary.From([]);

        Assert.Equal(0, summary.Runs);
        Assert.Null(summary.TypicalSeconds);
        Assert.Null(summary.LastRunAt);
        Assert.Null(summary.CounterUsed);
    }

    [Fact]
    public void TheTypicalRun_IsTheMedian_WithTheFastestAndSlowestNamed()
    {
        var summary = RouteRunSummary.From(
        [
            Run(1, 0, 40),
            Run(2, 1440, 35),
            Run(3, 2880, 90),
            Run(4, 4320, 38),
        ]);

        Assert.Equal(4, summary.Runs);
        // 38 and 40 in the middle: one jam does not move it.
        Assert.Equal(39 * 60, summary.TypicalSeconds);
        Assert.Equal((35 * 60, 2L), (summary.FastestSeconds, summary.FastestTripId));
        Assert.Equal((90 * 60, 3L), (summary.SlowestSeconds, summary.SlowestTripId));
        Assert.Equal(T0.AddMinutes(4320), summary.LastRunAt);
    }

    [Fact]
    public void TheDistance_IsTheOdometersWhenKnown_AndTheCounterOnlyCountsRunsThatReportIt()
    {
        var summary = RouteRunSummary.From(
        [
            Run(1, 0, 40, km: 44, counter: 700, odometerStart: 1000, odometerEnd: 1048),
            Run(2, 1440, 40, km: 46, counter: 750),
            Run(3, 2880, 40, km: 50),
        ]);

        Assert.Equal(48, summary.TypicalDistanceKm);
        Assert.Equal(1450, summary.CounterUsed);
        Assert.Equal(48 + 46, summary.CounterDistanceKm);
    }

    // The point a distance and bearing away from a start, on a sphere.
    private static (double Latitude, double Longitude) Offset(double latitude, double longitude, double meters, double bearing)
    {
        const double radius = 6_371_000;
        var d = meters / radius;
        var b = bearing * Math.PI / 180;
        var lat1 = latitude * Math.PI / 180;
        var lon1 = longitude * Math.PI / 180;
        var lat2 = Math.Asin(Math.Sin(lat1) * Math.Cos(d) + Math.Cos(lat1) * Math.Sin(d) * Math.Cos(b));
        var lon2 = lon1 + Math.Atan2(Math.Sin(b) * Math.Sin(d) * Math.Cos(lat1), Math.Cos(d) - Math.Sin(lat1) * Math.Sin(lat2));
        return (lat2 * 180 / Math.PI, lon2 * 180 / Math.PI);
    }
}
