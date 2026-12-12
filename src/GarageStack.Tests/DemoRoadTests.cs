using GarageStack.Core.Helpers;
using GarageStack.Data.Demo;

namespace GarageStack.Tests;

/// <summary>Where a demo car is along a road the Demo Controls drive it on, and how it drives there.</summary>
public class DemoRoadTests
{
    // East along a line of latitude, then north: two stretches with a speed at each fix.
    private static readonly (double Lat, double Lon, double SpeedKmh)[] Road =
    [
        (52.0, 5.00, 40),
        (52.0, 5.02, 60),
        (52.01, 5.02, 30),
    ];

    private static readonly double FirstKm = GeoHelper.Haversine(52.0, 5.00, 52.0, 5.02);
    private static readonly double SecondKm = GeoHelper.Haversine(52.0, 5.02, 52.01, 5.02);

    [Fact]
    public void HalfwayAlongAStretch_LiesBetweenItsFixes_AtTheSpeedBetweenTheirs_FacingItsWay()
    {
        var at = DemoRoad.At(Road, FirstKm / 2);

        Assert.Equal((52.0, 5.01), (at.Latitude, Math.Round(at.Longitude, 6)));
        Assert.Equal(50, at.SpeedKmh, 6);
        Assert.Equal(90, at.Heading, 0.1);
        Assert.Equal(FirstKm / 2, at.Km, 6);
    }

    [Fact]
    public void OnTheNextStretch_FacesItsWay()
    {
        var at = DemoRoad.At(Road, FirstKm + SecondKm / 4);

        Assert.Equal(0, at.Heading, 0.1);
        Assert.Equal(52.0025, at.Latitude, 6);
        Assert.Equal(52.5, at.SpeedKmh, 6);
    }

    [Fact]
    public void PastTheEnd_StaysAtTheEnd_AndBeforeTheStart_AtTheStart()
    {
        var end = DemoRoad.At(Road, 100);
        Assert.Equal((52.01, 5.02, 30.0), (end.Latitude, end.Longitude, end.SpeedKmh));
        Assert.Equal(FirstKm + SecondKm, end.Km, 6);

        var start = DemoRoad.At(Road, -1);
        Assert.Equal((52.0, 5.00, 40.0, 0.0), (start.Latitude, start.Longitude, start.SpeedKmh, start.Km));
    }

    [Fact]
    public void ARoadOfOneFix_IsRefused() =>
        Assert.Throws<ArgumentException>(() => DemoRoad.At([(52.0, 5.0, 30)], 1));

    // The road the demo car drives on starts where its trip in progress ends, so the car leaves from
    // the end of the route the dashboard draws.
    [Fact]
    public void TheZsRoadAhead_StartsWhereItsTripInProgressEnds()
    {
        var car = DemoCars.ZsEv;
        var end = car.Trips.InProgress!.Points[^1];

        Assert.Equal((end.Latitude, end.Longitude, end.Speed), (car.RoadAhead[0].Lat, car.RoadAhead[0].Lon, (double?)car.RoadAhead[0].SpeedKmh));
    }
}
