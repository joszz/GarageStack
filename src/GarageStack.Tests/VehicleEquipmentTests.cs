using System.Text.Json;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using Door = GarageStack.Core.Helpers.VehicleEquipment.Door;

namespace GarageStack.Tests;

// Codes as saic-python-mqtt-gateway 0.14.0-rc5 reads them (src/vehicle_info.py), with the values
// real cars send in its tests/fixtures/vehicle_model_configurations.json.
public class VehicleEquipmentTests
{
    private static Vehicle Car(params (string Key, string Value)[] config) => new()
    {
        Vin = "FAKEVN00000000001",
        ConfigJson = config.Length == 0 ? null : JsonSerializer.Serialize(config.ToDictionary(c => c.Key, c => c.Value)),
    };

    // The Cyberster has two doors; a missing or malformed mask keeps every door.
    [Theory]
    [InlineData("1100", Door.Driver, true)]
    [InlineData("1100", Door.Passenger, true)]
    [InlineData("1100", Door.RearLeft, false)]
    [InlineData("1100", Door.RearRight, false)]
    [InlineData("1111", Door.RearRight, true)]
    [InlineData("110", Door.RearLeft, true)]
    [InlineData("11x0", Door.RearRight, true)]
    public void HasDoor_FollowsTheMask(string mask, Door door, bool expected)
    {
        Assert.Equal(expected, VehicleEquipment.HasDoor(Car(("DOOR", mask)), door));
    }

    [Fact]
    public void HasDoor_EveryDoor_WithoutCodes()
    {
        Assert.All(Enum.GetValues<Door>(), door => Assert.True(VehicleEquipment.HasDoor(Car(), door)));
    }

    // 1111 on the HS, 1000 on the MG3 (the driver's window only), 0000 on the MG4 and MG S5.
    [Theory]
    [InlineData("1111", Door.RearRight, true)]
    [InlineData("1000", Door.Driver, true)]
    [InlineData("1000", Door.Passenger, false)]
    [InlineData("0000", Door.Driver, false)]
    [InlineData("000", Door.Driver, true)]
    [InlineData("10x0", Door.RearRight, true)]
    public void ReportsWindow_FollowsTheMask(string mask, Door door, bool expected)
    {
        Assert.Equal(expected, VehicleEquipment.ReportsWindow(Car(("WINDOW", mask)), door));
    }

    [Fact]
    public void ReportsWindow_EveryWindow_WithoutCodes()
    {
        Assert.All(Enum.GetValues<Door>(), door => Assert.True(VehicleEquipment.ReportsWindow(Car(), door)));
    }

    // 0 on most cars, 3 on the ZS EV and MG S9 that have one; 2 alone is not a sunroof.
    [Theory]
    [InlineData("0", false)]
    [InlineData("2", false)]
    [InlineData("3", true)]
    [InlineData("1", true)]
    [InlineData("x", true)]
    public void ReportsSunroof_FollowsS35(string value, bool expected)
    {
        Assert.Equal(expected, VehicleEquipment.ReportsSunroof(Car(("S35", value))));
    }

    [Fact]
    public void ReportsSunroof_WithoutTheCode()
    {
        Assert.True(VehicleEquipment.ReportsSunroof(Car()));
    }

    // Only the code counts, not an item name that matches it apart from case.
    [Fact]
    public void ReportsSunroof_IgnoresAnItemNameInAnotherCase()
    {
        Assert.True(VehicleEquipment.ReportsSunroof(Car(("s35", "0"))));
    }

    [Theory]
    [InlineData(null, "0", false)]
    [InlineData(null, "3", true)]
    [InlineData(true, "0", true)]
    [InlineData(false, "3", false)]
    public void HasSunroof_UserFirstThenCodes(bool? setting, string code, bool expected)
    {
        var car = Car(("S35", code));
        car.HasSunroof = setting;

        Assert.Equal(expected, VehicleEquipment.HasSunroof(car));
        Assert.Equal(expected, VehicleEquipment.WithoutMissingEquipment(AllOpen(), car).SunRoofOpen is not null);
    }

    // The gateway's TestPowerTailgate cases.
    [Theory]
    [InlineData("MIS3E S", null, true)] // MG S6 EV
    [InlineData("EH32 S", null, false)]
    [InlineData("MIS3E L", null, false)] // its long variant
    [InlineData("EH32 S", "0", false)]
    [InlineData("MIS3E S", "0", false)]
    [InlineData("EH32 S", "2", true)]
    [InlineData("MIS3E L", "2", true)]
    [InlineData("EH32 S", "1", false)]
    [InlineData("MIS3E S", "1", true)]
    public void ReportsPowerTailgate_LikeTheApp(string series, string? ctrlBoot, bool expected)
    {
        var car = ctrlBoot is null
            ? Car(("hw_version", series))
            : Car(("hw_version", series), ("CTRLBOOT", ctrlBoot));

        Assert.Equal(expected, VehicleEquipment.ReportsPowerTailgate(car));
    }

    // The user's say wins either way; without it the codes decide.
    [Theory]
    [InlineData(null, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void HasPowerTailgate_UserFirstThenCodes(bool? setting, bool expected)
    {
        var car = Car(("hw_version", "MIS3E S"));
        car.HasPowerTailgate = setting;

        Assert.Equal(expected, VehicleEquipment.HasPowerTailgate(car));
    }

    [Fact]
    public void HasPowerTailgate_OffWithoutCodesOrSetting()
    {
        Assert.False(VehicleEquipment.HasPowerTailgate(Car()));
    }

    // 1 on the MG4 (EH32 S), Cyberster and HS; 2 on/off on the ZS32 EU and ZP22; 0 on the MG5
    // (EP22 UK), the Marvel R (EP21) and the ZS EV, whose seats the gateway never switches.
    [Theory]
    [InlineData("1", 3)]
    [InlineData("2", 1)]
    [InlineData("0", 0)]
    [InlineData("3", 0)]
    [InlineData(" 2 ", 1)]
    [InlineData("", 3)]
    public void SeatHeatingMaxLevel_FollowsTheHeatedSeatCode(string code, int expected)
    {
        Assert.Equal(expected, VehicleEquipment.SeatHeatingMaxLevel(Car(("HeatedSeat", code))));
    }

    [Fact]
    public void SeatHeatingMaxLevel_EveryLevel_WithoutTheCode()
    {
        Assert.Equal(VehicleEquipment.SeatHeatingLevelMax, VehicleEquipment.SeatHeatingMaxLevel(Car()));
        Assert.Equal(VehicleEquipment.SeatHeatingLevelMax, VehicleEquipment.SeatHeatingMaxLevel(Car(("S35", "0"))));
    }

    // SWH 1 on the MG4 Urban (AH4EM), 0 on the HS, S9, MG3 and ZS hybrid. The Marvel R sends none
    // and has no heated steering wheel: kept until its owner says so (discussion 527).
    [Theory]
    [InlineData("1", true)]
    [InlineData("0", false)]
    [InlineData(" 0 ", false)]
    [InlineData("", true)]
    public void ReportsSteeringWheelHeating_FollowsTheSwhCode(string code, bool expected)
    {
        Assert.Equal(expected, VehicleEquipment.ReportsSteeringWheelHeating(Car(("SWH", code))));
    }

    // BHI 0 on the Marvel R, whose battery heats only on a schedule (issue #849); 1 on a plug-in HS.
    [Theory]
    [InlineData("1", true)]
    [InlineData("0", false)]
    [InlineData(" 0 ", false)]
    [InlineData("", true)]
    public void CanHeatBatteryNow_FollowsTheBhiCode(string code, bool expected)
    {
        Assert.Equal(expected, VehicleEquipment.CanHeatBatteryNow(Car(("SBH", "1"), ("BHI", code))));
    }

    [Fact]
    public void CanHeatBatteryNow_WithoutTheCode() =>
        Assert.True(VehicleEquipment.CanHeatBatteryNow(Car(("hw_version", "EP21"))));

    [Fact]
    public void ReportsSteeringWheelHeating_WithoutTheCode()
    {
        Assert.True(VehicleEquipment.ReportsSteeringWheelHeating(Car(("hw_version", "EP21"), ("HeatedSeat", "0"))));
    }

    // The user's say wins either way; without it the code decides.
    [Theory]
    [InlineData(null, "0", false)]
    [InlineData(null, "1", true)]
    [InlineData(true, "0", true)]
    [InlineData(false, "1", false)]
    public void HasSteeringWheelHeating_UserFirstThenCodes(bool? setting, string code, bool expected)
    {
        var car = Car(("SWH", code));
        car.HasSteeringWheelHeating = setting;

        Assert.Equal(expected, VehicleEquipment.HasSteeringWheelHeating(car));
    }

    [Theory]
    [InlineData(Equipment.PowerTailgate)]
    [InlineData(Equipment.SteeringWheelHeating)]
    [InlineData(Equipment.Sunroof)]
    public void Set_IsWhatSettingReadsBack(Equipment equipment)
    {
        var car = Car();

        Assert.Null(VehicleEquipment.Setting(car, equipment));
        VehicleEquipment.Set(car, equipment, false);
        Assert.False(VehicleEquipment.Setting(car, equipment));
        VehicleEquipment.Set(car, equipment, true);
        Assert.True(VehicleEquipment.Setting(car, equipment));
    }

    // A car without it reports "off" all the same, which would show a switch that does nothing.
    [Fact]
    public void WithoutMissingEquipment_ClearsTheSteeringWheelOfACarWithoutIt()
    {
        var car = Car(("SWH", "1"));
        car.HasSteeringWheelHeating = false;

        var shown = VehicleEquipment.WithoutMissingEquipment(AllOpen(), car);

        Assert.Null(shown.SteeringWheelHeating);
        Assert.True(shown.SunRoofOpen);
    }

    [Fact]
    public void WithoutMissingEquipment_ClearsTheRearDoorsAndSunroofOfATwoDoorCar()
    {
        var car = Car(("DOOR", "1100"), ("S35", "0"));
        var snapshot = AllOpen();

        var shown = VehicleEquipment.WithoutMissingEquipment(snapshot, car);

        Assert.True(shown.DriverDoorOpen);
        Assert.True(shown.PassengerDoorOpen);
        Assert.True(shown.DriverWindowOpen);
        Assert.True(shown.PassengerWindowOpen);
        Assert.True(shown.TrunkOpen);
        Assert.Null(shown.RearLeftDoorOpen);
        Assert.Null(shown.RearRightDoorOpen);
        Assert.Null(shown.RearLeftWindowOpen);
        Assert.Null(shown.RearRightWindowOpen);
        Assert.Null(shown.SunRoofOpen);
    }

    // The MG S5 of issue #869 (WINDOW 0000) and the MG3 (1000): the doors stay, the windows the
    // car does not report go.
    [Fact]
    public void WithoutMissingEquipment_ClearsTheWindowsTheCarDoesNotReport()
    {
        var noWindows = VehicleEquipment.WithoutMissingEquipment(AllOpen(), Car(("DOOR", "1111"), ("WINDOW", "0000"), ("S35", "3")));
        var driverOnly = VehicleEquipment.WithoutMissingEquipment(AllOpen(), Car(("DOOR", "1111"), ("WINDOW", "1000"), ("S35", "3")));

        Assert.True(noWindows.RearRightDoorOpen);
        Assert.True(noWindows.SunRoofOpen);
        Assert.Null(noWindows.DriverWindowOpen);
        Assert.Null(noWindows.PassengerWindowOpen);
        Assert.Null(noWindows.RearLeftWindowOpen);
        Assert.Null(noWindows.RearRightWindowOpen);
        Assert.True(driverOnly.DriverWindowOpen);
        Assert.Null(driverOnly.PassengerWindowOpen);
        Assert.Null(driverOnly.RearRightWindowOpen);
    }

    // The snapshot may be the repository's cached one, so it is never changed.
    [Fact]
    public void WithoutMissingEquipment_LeavesTheOriginalAlone()
    {
        var snapshot = AllOpen();

        var shown = VehicleEquipment.WithoutMissingEquipment(snapshot, Car(("DOOR", "1100"), ("S35", "0")));

        Assert.NotSame(snapshot, shown);
        Assert.True(snapshot.RearLeftDoorOpen);
        Assert.True(snapshot.SunRoofOpen);
    }

    [Fact]
    public void WithoutMissingEquipment_SameSnapshotWhenTheCarHasEverything()
    {
        var snapshot = AllOpen();

        Assert.Same(snapshot, VehicleEquipment.WithoutMissingEquipment(snapshot, Car(("DOOR", "1111"), ("WINDOW", "1111"), ("S35", "3"))));
        Assert.Same(snapshot, VehicleEquipment.WithoutMissingEquipment(snapshot, Car()));
    }

    private static TelemetrySnapshot AllOpen() => new()
    {
        DriverDoorOpen = true,
        PassengerDoorOpen = true,
        RearLeftDoorOpen = true,
        RearRightDoorOpen = true,
        DriverWindowOpen = true,
        PassengerWindowOpen = true,
        RearLeftWindowOpen = true,
        RearRightWindowOpen = true,
        TrunkOpen = true,
        SunRoofOpen = true,
        SteeringWheelHeating = false,
    };
}
