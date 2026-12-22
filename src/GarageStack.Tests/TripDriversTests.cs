using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class TripDriversTests
{
    private static readonly VehicleDriver Sam = new() { Id = 1, Name = "Sam", TrackerIds = ["fake-phone-a", "app:fake-tablet"] };
    private static readonly VehicleDriver Robin = new() { Id = 2, Name = "Robin", TrackerIds = ["app:fake-phone-b"] };
    private static readonly VehicleDriver[] Both = [Sam, Robin];

    private static TripDriverLabel Phones(params string[] phones) => TripDriverLabel.None with { Phones = phones };

    [Fact]
    public void OnePhoneOnBoard_SaysWhoDrove()
    {
        var label = TripDrivers.Relabel(Phones("app:fake-tablet", "fake-unknown"), Both);

        Assert.Equal(1, label.DriverId);
        Assert.False(label.IsManual);
        Assert.Equal([1], label.OnBoard);
    }

    [Fact]
    public void TwoDriversOnBoard_LeaveItOpen()
    {
        var label = TripDrivers.Relabel(Phones("app:fake-phone-b", "fake-phone-a"), Both);

        Assert.Null(label.DriverId);
        Assert.Equal([1, 2], label.OnBoard);
    }

    [Fact]
    public void NoKnownPhone_LeavesNobody()
    {
        var label = TripDrivers.Relabel(Phones("fake-unknown"), Both);

        Assert.Null(label.DriverId);
        Assert.Empty(label.OnBoard);
    }

    [Fact]
    public void AChoice_StaysThroughAChange_UntilTheDriverIsRemoved()
    {
        var chosen = TripDrivers.Choose(TripDrivers.Relabel(Phones("fake-phone-a"), Both), 2);
        Assert.Equal((2, true), (chosen.DriverId, chosen.IsManual));

        var kept = TripDrivers.Relabel(chosen, Both);
        Assert.Equal((2, true), (kept.DriverId, kept.IsManual));

        var removed = TripDrivers.Relabel(chosen, [Sam]);
        Assert.Equal((1, false), (removed.DriverId, removed.IsManual));
    }

    [Fact]
    public void ChoosingNobody_HandsBackToThePhones()
    {
        var chosen = TripDrivers.Choose(TripDrivers.Relabel(Phones("fake-phone-a"), Both), 2);

        var back = TripDrivers.Choose(chosen, null);

        Assert.Equal((1, false), (back.DriverId, back.IsManual));
    }

    [Fact]
    public void AJoin_KeepsAChoice_OrAsksWhenTwoPhonesWentAlong()
    {
        var first = TripDrivers.Relabel(Phones("fake-phone-a"), Both);
        var second = TripDrivers.Relabel(Phones("app:fake-phone-b"), Both);

        var asked = TripDrivers.Join(first, second);
        var chosen = TripDrivers.Join(first, TripDrivers.Choose(second, 2));

        Assert.Null(asked.DriverId);
        Assert.Equal([1, 2], asked.OnBoard);
        Assert.Equal(["fake-phone-a", "app:fake-phone-b"], asked.Phones);
        Assert.Equal((2, true), (chosen.DriverId, chosen.IsManual));
    }

    [Fact]
    public void Same_ComparesTheDriverAndWhoWasOnBoard()
    {
        var label = TripDrivers.Relabel(Phones("fake-phone-a"), Both);

        Assert.True(TripDrivers.Same(label, label with { OnBoard = [1] }));
        Assert.False(TripDrivers.Same(label, label with { IsManual = true }));
        Assert.False(TripDrivers.Same(label, label with { OnBoard = [1, 2] }));
    }
}
