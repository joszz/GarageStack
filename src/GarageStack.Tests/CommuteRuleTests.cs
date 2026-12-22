using GarageStack.Api.Endpoints;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class CommuteRuleTests
{
    // About 111 m per thousandth of a degree of latitude.
    private const double HomeLat = 52.0000, WorkLat = 52.1000, ShopLat = 52.0500, Lon = 5.0;

    private static readonly CommutePlace Home = new() { Kind = CommutePlaceKind.Home, Latitude = HomeLat, Longitude = Lon };
    private static readonly CommutePlace Work = new() { Kind = CommutePlaceKind.Work, Latitude = WorkLat, Longitude = Lon };

    private static bool Commute(double fromLat, double toLat, params CommutePlace[] places) =>
        CommuteRule.IsCommute(fromLat, Lon, toLat, Lon, places);

    [Fact]
    public void HomeToWork_AndBack_AreCommutes()
    {
        Assert.True(Commute(HomeLat, WorkLat, Home, Work));
        Assert.True(Commute(WorkLat, HomeLat, Home, Work));
    }

    [Fact]
    public void ATripWithOnlyOneEndAtHomeOrWork_IsNoCommute()
    {
        Assert.False(Commute(HomeLat, ShopLat, Home, Work));
        Assert.False(Commute(ShopLat, WorkLat, Home, Work));
        Assert.False(Commute(HomeLat, HomeLat, Home, Work));
    }

    // A car parks down the street, or in the office garage.
    [Fact]
    public void AnEndWithinTheRadius_CountsAsThePlace()
    {
        var widerHome = new CommutePlace { Kind = CommutePlaceKind.Home, Latitude = HomeLat, Longitude = Lon, RadiusMeters = 400 };

        Assert.True(Commute(HomeLat + 0.002, WorkLat, Home, Work));
        Assert.False(Commute(HomeLat + 0.003, WorkLat, Home, Work));
        Assert.True(Commute(HomeLat + 0.003, WorkLat, widerHome, Work));
    }

    [Fact]
    public void AnyOfSeveralWorkPlaces_Counts()
    {
        var otherOffice = new CommutePlace { Kind = CommutePlaceKind.Work, Latitude = ShopLat, Longitude = Lon };

        Assert.True(Commute(HomeLat, ShopLat, Home, Work, otherOffice));
    }

    [Fact]
    public void WithoutAWorkPlace_NothingIsACommute()
    {
        Assert.False(Commute(HomeLat, WorkLat, Home));
    }
}

public class OtherPlacePurposeTests
{
    private const double HomeLat = 52.0000, WorkLat = 52.1000, MumLat = 52.0500, ChurchLat = 52.0700, LunchLat = 52.0950, FarLat = 52.3, Lon = 5.0;

    private static readonly CommutePlace Home = new() { Id = 1, Kind = CommutePlaceKind.Home, Latitude = HomeLat, Longitude = Lon };
    private static readonly CommutePlace Work = new() { Id = 2, Kind = CommutePlaceKind.Work, Latitude = WorkLat, Longitude = Lon };
    private static readonly CommutePlace Mum = Other(3, MumLat, TripPurpose.Private);
    private static readonly CommutePlace Church = Other(4, ChurchLat, TripPurpose.Private);
    private static readonly CommutePlace Lunch = Other(5, LunchLat, TripPurpose.Business);

    private static CommutePlace Other(int id, double latitude, TripPurpose? purpose, int radius = 250) => new()
    {
        Id = id,
        Kind = CommutePlaceKind.Other,
        Latitude = latitude,
        Longitude = Lon,
        Purpose = purpose,
        RadiusMeters = radius,
    };

    private static TripPurpose? Purpose(double fromLat, double toLat, params CommutePlace[] places) =>
        CommuteRule.AutomaticPurpose(fromLat, Lon, toLat, Lon, places);

    [Fact]
    public void ATripEndingAtAnotherPlace_TakesItsPurpose()
    {
        Assert.Equal(TripPurpose.Private, Purpose(HomeLat, MumLat, Home, Work, Mum, Lunch));
        Assert.Equal(TripPurpose.Business, Purpose(WorkLat, LunchLat, Home, Work, Mum, Lunch));
    }

    // The drive back from the church ends at home, which has no purpose, so the start decides.
    [Fact]
    public void ATripStartingAtAnotherPlace_TakesItsPurpose_WhenTheEndHasNone()
    {
        Assert.Equal(TripPurpose.Private, Purpose(MumLat, HomeLat, Home, Work, Mum));
        Assert.Equal(TripPurpose.Business, Purpose(LunchLat, WorkLat, Home, Work, Lunch));
    }

    [Fact]
    public void WhenBothEndsAreOtherPlaces_TheEndWins()
    {
        Assert.Equal(TripPurpose.Business, Purpose(MumLat, LunchLat, Home, Work, Mum, Lunch));
        Assert.Equal(TripPurpose.Private, Purpose(LunchLat, MumLat, Home, Work, Mum, Lunch));
    }

    [Fact]
    public void ACommuteBetweenHomeAndWork_StaysACommute_EvenWithOtherPlacesAround()
    {
        var nearWork = Other(6, WorkLat + 0.0005, TripPurpose.Private);

        Assert.Equal(TripPurpose.Commute, Purpose(HomeLat, WorkLat, Home, Work, nearWork));
    }

    [Fact]
    public void ATripBetweenPlacesWithNoPurpose_GetsNone()
    {
        Assert.Null(Purpose(HomeLat, WorkLat + 0.05, Home, Work, Mum));
        Assert.Null(Purpose(HomeLat, FarLat, Home, Work, Mum, Church, Lunch));
        Assert.Null(Purpose(HomeLat, WorkLat, Home));
    }

    [Fact]
    public void AnOtherPlaceWithoutAPurpose_LabelsNothing()
    {
        Assert.Null(Purpose(HomeLat, MumLat, Home, Work, Other(7, MumLat, purpose: null)));
    }

    // A car parks down the street: the same radius rule as home and work.
    [Fact]
    public void AnEndWithinTheRadius_CountsAsThePlace()
    {
        Assert.Equal(TripPurpose.Private, Purpose(HomeLat, MumLat + 0.002, Mum));
        Assert.Null(Purpose(HomeLat, MumLat + 0.003, Mum));
        Assert.Equal(TripPurpose.Private, Purpose(HomeLat, MumLat + 0.003, Other(3, MumLat, TripPurpose.Private, radius: 400)));
    }

    [Fact]
    public void WherePlacesOverlap_TheNearestWins_ThenTheOldest()
    {
        var wide = Other(8, MumLat, TripPurpose.Business, radius: 1000);
        var near = Other(9, MumLat + 0.001, TripPurpose.Private, radius: 250);
        var twin = Other(10, MumLat + 0.001, TripPurpose.Business, radius: 250);

        Assert.Equal(TripPurpose.Private, Purpose(HomeLat, MumLat + 0.001, wide, near));
        // Same distance: the place added first, whatever order the list comes in.
        Assert.Equal(TripPurpose.Private, CommuteRule.NearestPlace(MumLat + 0.001, Lon, [near, twin])?.Purpose);
        Assert.Equal(TripPurpose.Private, CommuteRule.NearestPlace(MumLat + 0.001, Lon, [twin, near])?.Purpose);
    }

    // Mum's house is a place, the client's office is not: coming from somewhere unsaved says nothing.
    [Fact]
    public void ATripFromAnotherPlaceToAnUnsavedOne_StaysUnclassified()
    {
        Assert.Null(Purpose(MumLat, FarLat, Home, Work, Mum));
        Assert.Null(Purpose(LunchLat, WorkLat + 0.05, Home, Work, Lunch));
    }

    [Fact]
    public void ATripFromAnotherPlaceToHomeOrWork_StillTakesTheStartsPurpose()
    {
        Assert.Equal(TripPurpose.Private, Purpose(MumLat, HomeLat, Home, Work, Mum));
        Assert.Equal(TripPurpose.Business, Purpose(LunchLat, WorkLat, Home, Work, Lunch));
    }

    // A neighbour's house saved 200 m from home: the circles overlap, home is nearer to the door.
    [Fact]
    public void AnOtherPlaceOverlappingHome_DoesNotLabelTheTripsThatEndAtHome()
    {
        var neighbour = Other(12, HomeLat + 0.0018, TripPurpose.Private);

        Assert.Null(Purpose(FarLat, HomeLat, Home, Work, neighbour));
        Assert.Equal(TripPurpose.Private, Purpose(FarLat, HomeLat + 0.0018, Home, Work, neighbour));
    }

    [Fact]
    public void AnOtherPlaceOverlappingWork_DoesNotLabelTheTripsThatEndAtWork()
    {
        var neighbour = Other(13, WorkLat + 0.0018, TripPurpose.Private);

        Assert.Null(Purpose(FarLat, WorkLat, Home, Work, neighbour));
    }

    [Fact]
    public void AHomeOrWorkPlaceWithAStrayPurpose_LabelsNothingByIt()
    {
        var home = new CommutePlace { Id = 11, Kind = CommutePlaceKind.Home, Latitude = HomeLat, Longitude = Lon, Purpose = TripPurpose.Private };

        Assert.Null(Purpose(FarLat, HomeLat, home));
    }
}

public class CommutePlaceValidationTests
{
    private static CommutePlaceRequest Valid() => new(CommutePlaceKind.Work, " Office ", 52.1, 5.0, 250);

    private static CommutePlace Place(int id, CommutePlaceKind kind) => new() { Id = id, Kind = kind, Latitude = 52.0, Longitude = 5.0 };

    [Fact]
    public void AValidPlace_Passes()
    {
        Assert.Null(CommutePlaceEndpoints.Validate(Valid()));
        Assert.Null(CommutePlaceEndpoints.Validate(Valid() with { RadiusMeters = null, Label = null }));
    }

    [Theory]
    [InlineData(null, 52.1, 5.0, 250, "commutePlace.kindRequired")]
    [InlineData(CommutePlaceKind.Home, 91.0, 5.0, 250, "commutePlace.invalidPosition")]
    [InlineData(CommutePlaceKind.Home, 52.1, double.NaN, 250, "commutePlace.invalidPosition")]
    [InlineData(CommutePlaceKind.Home, null, 5.0, 250, "commutePlace.invalidPosition")]
    [InlineData(CommutePlaceKind.Home, 52.1, 5.0, 20, "commutePlace.invalidRadius")]
    [InlineData(CommutePlaceKind.Home, 52.1, 5.0, 5000, "commutePlace.invalidRadius")]
    public void AnInvalidPlace_IsRefusedWithItsCode(CommutePlaceKind? kind, double? lat, double? lon, int radius, string code)
    {
        Assert.Equal(code, CommutePlaceEndpoints.Validate(new CommutePlaceRequest(kind, null, lat, lon, radius))?.Code);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(10, null)]
    [InlineData(100, null)]
    [InlineData(0, "commutePlace.plugInInvalid")]
    [InlineData(45, "commutePlace.plugInInvalid")]
    [InlineData(110, "commutePlace.plugInInvalid")]
    public void ThePlugInLevel_Is10To100InStepsOf10(int? percent, string? code) =>
        Assert.Equal(code, CommutePlaceEndpoints.Validate(Valid() with { PlugInBelowPercent = percent })?.Code);

    [Fact]
    public void AnotherPlace_NeedsANameAndAPurpose()
    {
        var other = Valid() with { Kind = CommutePlaceKind.Other, Label = "Mum's house", Purpose = TripPurpose.Private };

        Assert.Null(CommutePlaceEndpoints.Validate(other));
        Assert.Equal("commutePlace.labelRequired", CommutePlaceEndpoints.Validate(other with { Label = null })?.Code);
        Assert.Equal("commutePlace.labelRequired", CommutePlaceEndpoints.Validate(other with { Label = "  " })?.Code);
        Assert.Equal("commutePlace.purposeRequired", CommutePlaceEndpoints.Validate(other with { Purpose = null })?.Code);
    }

    [Fact]
    public void HomeAndWork_NeedNeitherANameNorAPurpose()
    {
        Assert.Null(CommutePlaceEndpoints.Validate(Valid() with { Kind = CommutePlaceKind.Home, Label = null, Purpose = null }));
        Assert.Null(CommutePlaceEndpoints.Validate(Valid() with { Label = null, Purpose = TripPurpose.Private }));
    }

    [Fact]
    public void ATooLongLabel_IsRefused()
    {
        var label = new string('x', CommutePlaceLimits.LabelMaxLength + 1);

        Assert.Equal("commutePlace.labelTooLong", CommutePlaceEndpoints.Validate(Valid() with { Label = label })?.Code);
    }

    [Fact]
    public void ASecondHome_IsRefused_WhetherAddedOrChangedTo()
    {
        List<CommutePlace> existing = [Place(1, CommutePlaceKind.Home), Place(2, CommutePlaceKind.Work)];
        var home = Valid() with { Kind = CommutePlaceKind.Home };

        Assert.Equal("commutePlace.homeExists", CommutePlaceEndpoints.CheckFits(existing, home, current: null)?.Code);
        Assert.Equal("commutePlace.homeExists", CommutePlaceEndpoints.CheckFits(existing, home, existing[1])?.Code);
        Assert.Null(CommutePlaceEndpoints.CheckFits(existing, Valid(), current: null));
        Assert.Null(CommutePlaceEndpoints.CheckFits(existing, home, existing[0]));
    }

    // Saved before one home was the rule: either can still be moved, or turned into a work place.
    [Fact]
    public void ACarWithTwoHomes_CanStillEditBoth()
    {
        List<CommutePlace> existing = [Place(1, CommutePlaceKind.Home), Place(2, CommutePlaceKind.Home)];

        Assert.Null(CommutePlaceEndpoints.CheckFits(existing, Valid() with { Kind = CommutePlaceKind.Home }, existing[0]));
        Assert.Null(CommutePlaceEndpoints.CheckFits(existing, Valid(), existing[1]));
    }

    [Fact]
    public void APlacePastTheLimit_IsRefused_ButEditingOneIsNot()
    {
        var existing = Enumerable.Range(1, CommutePlaceLimits.MaxPerVehicle).Select(id => Place(id, CommutePlaceKind.Work)).ToList();

        Assert.Equal("commutePlace.limitReached", CommutePlaceEndpoints.CheckFits(existing, Valid(), current: null)?.Code);
        Assert.Null(CommutePlaceEndpoints.CheckFits(existing, Valid(), existing[0]));
    }
}
