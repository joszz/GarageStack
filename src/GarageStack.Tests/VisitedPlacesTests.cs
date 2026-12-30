using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class VisitedPlacesTests
{
    private static readonly DateTime Monday = new(2026, 3, 2, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Later = Monday.AddYears(1);

    private static readonly (double Latitude, double Longitude) Home = (52.3676, 4.9041);
    private static readonly (double Latitude, double Longitude) Garage = (52.0907, 5.1215);
    private static readonly (double Latitude, double Longitude) Beach = (52.1135, 4.2810);

    private static readonly CommutePlace SavedHome = new()
    {
        Id = 7,
        Kind = CommutePlaceKind.Home,
        Latitude = Home.Latitude,
        Longitude = Home.Longitude,
        RadiusMeters = 250,
    };

    // Leaves so many hours after Monday 08:00 and drives half an hour.
    private static TripLogEntry Trip(
        long id, double hour, (double Latitude, double Longitude) from, (double Latitude, double Longitude) to,
        double km = 45, PlaceAddress? address = null) => new(
        id, Monday.AddHours(hour), Monday.AddHours(hour + 0.5), km,
        from.Latitude, from.Longitude, to.Latitude, to.Longitude, null, null, null, address, null, null);

    private static (double Latitude, double Longitude) North((double Latitude, double Longitude) spot, double metres) =>
        (spot.Latitude + metres / 111_195, spot.Longitude);

    private static PlaceAddress Address(string number) => new(null, "Dorpsstraat", number, "Utrecht", null, "nl");

    [Fact]
    public void Trips_AreGroupedByWhereTheyEnd_TheMostVisitedFirst()
    {
        TripLogEntry[] trips =
        [
            Trip(1, 0, Home, Garage),
            Trip(2, 2, Garage, Home),
            Trip(3, 24, Home, North(Garage, 100)),
            Trip(4, 28, North(Garage, 100), Beach),
        ];

        var places = VisitedPlaces.List(trips, [], Later);

        Assert.Equal([2, 1, 1], places.Select(p => p.Visits));
        Assert.Equal(3, places[0].LatestTripId);
        Assert.Equal(trips[2].EndedAt, places[0].LastVisitAt);
        // Among as many visits, the latest first.
        Assert.Equal([4L, 2L], places.Skip(1).Select(p => p.LatestTripId));
        // The usual stay is the middle one: 1.5 and 3.5 hours.
        Assert.Equal(150, places[0].TypicalStayMinutes!.Value, 3);
    }

    [Fact]
    public void EndsFurtherApart_AreTwoPlaces_UnlessASavedPlaceHoldsBoth()
    {
        TripLogEntry[] trips = [Trip(1, 0, Beach, Home), Trip(2, 5, Home, Beach), Trip(3, 10, Beach, North(Home, 200))];

        Assert.Equal(3, VisitedPlaces.List(trips, [], Later).Count);

        var home = VisitedPlaces.List(trips, [SavedHome], Later)[0];
        Assert.Equal(2, home.Visits);
        Assert.Equal(new SavedPlaceName(7, CommutePlaceKind.Home, null), home.Saved);
        Assert.Equal(Home, (home.Latitude, home.Longitude));
    }

    // Moving the car on its own drive is no second visit, and the stay runs on. A real round trip is.
    [Fact]
    public void MovingTheCar_LeavesTheVisitGoing()
    {
        TripLogEntry[] trips =
        [
            Trip(1, 0, Beach, Home),
            Trip(2, 1, Home, North(Home, 50), km: 0.1),
            Trip(3, 4.5, North(Home, 50), Home, km: 20),
            Trip(4, 6, Home, Beach),
        ];

        var visits = VisitedPlaces.VisitsTo(1, trips, [], Later)!;

        Assert.Equal([3L, 1L], visits.Select(v => v.TripId));
        Assert.Equal([60, 240], visits.Select(v => v.StayMinutes!.Value));
    }

    [Fact]
    public void AHiddenTrip_IsNoVisit_ButEndsTheStayBeforeIt()
    {
        TripLogEntry[] trips = [Trip(1, 0, Home, Garage), Trip(2, 1.5, Garage, Beach) with { IsHidden = true }, Trip(3, 9, Beach, Home)];

        var places = VisitedPlaces.List(trips, [], Later);

        Assert.DoesNotContain(places, p => p.LatestTripId == 2);
        Assert.Equal(60, places.Single(p => p.LatestTripId == 1).TypicalStayMinutes);
    }

    [Fact]
    public void AStay_IsUnknown_WhenNobodySawTheCarComeOrGo()
    {
        // Still there.
        Assert.Null(VisitedPlaces.List([Trip(1, 0, Home, Garage)], [], Later)[0].TypicalStayMinutes);
        // The next trip starts somewhere else: a drive was missed.
        Assert.All(VisitedPlaces.List([Trip(1, 0, Home, Garage), Trip(2, 5, Home, Beach)], [], Later), p => Assert.Null(p.TypicalStayMinutes));
        // A drive no poll caught, either side.
        Assert.All(
            VisitedPlaces.List([Trip(1, 0, Home, Garage), Trip(2, 5, Garage, Beach) with { IsUnseen = true }, Trip(3, 9, Beach, Home)], [], Later),
            p => Assert.Null(p.TypicalStayMinutes));
    }

    [Fact]
    public void ATripAfterThePeriod_IsNoVisit_ButTellsHowLongTheLastOneWas()
    {
        TripLogEntry[] trips = [Trip(1, 0, Home, Garage), Trip(2, 3.5, Garage, Home)];

        var place = Assert.Single(VisitedPlaces.List(trips, [], Monday.AddHours(3)));

        Assert.Equal(1, place.LatestTripId);
        Assert.Equal(180, place.TypicalStayMinutes);
    }

    [Fact]
    public void TheAddress_IsTheOneMostVisitsAgreeOn()
    {
        TripLogEntry[] trips =
        [
            Trip(1, 0, Home, Garage, address: Address("1")),
            Trip(2, 24, Home, Garage, address: Address("1")),
            Trip(3, 48, Home, Garage, address: Address("3")),
            Trip(4, 72, Home, Garage, address: PlaceAddress.Empty),
            Trip(5, 96, Home, Garage),
        ];

        Assert.Equal(Address("1"), VisitedPlaces.List(trips, [], Later)[0].Address);
        Assert.Null(VisitedPlaces.List([trips[3], trips[4]], [], Later)[0].Address);
    }

    [Fact]
    public void VisitsTo_CountTheOdometersDistance_AndAreNullForATripThatIsNoVisit()
    {
        TripLogEntry[] trips = [Trip(1, 0, Home, Garage) with { OdometerStartKm = 1000, OdometerEndKm = 1047 }];

        Assert.Equal(47, Assert.Single(VisitedPlaces.VisitsTo(1, trips, [], Later)!).DistanceKm);
        Assert.Null(VisitedPlaces.VisitsTo(2, trips, [], Later));
    }
}
