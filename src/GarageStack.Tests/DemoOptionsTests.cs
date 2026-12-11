using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data.Demo;
using Microsoft.Extensions.Configuration;

namespace GarageStack.Tests;

public class DemoOptionsTests
{
    private static DemoOptions From(string? secondVehicle) =>
        DemoOptions.From(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [DemoOptions.SecondVehicleKey] = secondVehicle })
            .Build());

    [Fact]
    public void From_Unset_KeepsTheOneCar()
    {
        var demo = From(null);

        Assert.False(demo.SecondVehicle);
        Assert.Equal([DemoVehicleRepository.DemoVehicle.Vin], demo.Vehicles.Select(v => v.Vin));
    }

    [Fact]
    public void From_True_AddsTheSecondCar()
    {
        var demo = From("true");

        Assert.Equal(
            [DemoVehicleRepository.DemoVehicle.Vin, DemoVehicleRepository.SecondDemoVehicle.Vin],
            demo.Vehicles.Select(v => v.Vin));
    }

    [Fact]
    public async Task Repository_ListsAndFindsTheConfiguredCars()
    {
        var oneCar = new DemoVehicleRepository(From(null));
        var twoCars = new DemoVehicleRepository(From("true"));

        Assert.Single(await oneCar.GetAllAsync(TestContext.Current.CancellationToken));
        Assert.Null(await oneCar.GetByVinAsync(DemoVehicleRepository.SecondDemoVehicle.Vin, TestContext.Current.CancellationToken));
        Assert.Equal(2, (await twoCars.GetAllAsync(TestContext.Current.CancellationToken)).Count);
        Assert.NotNull(await twoCars.GetByVinAsync(DemoVehicleRepository.SecondDemoVehicle.Vin, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Repository_KeepsSettingsForTheCarTheyAreFor()
    {
        var ct = TestContext.Current.CancellationToken;
        var twoCars = new DemoVehicleRepository(From("true"));
        var second = DemoVehicleRepository.SecondDemoVehicle;

        await twoCars.SetSettingsAsync(second.Id, new VehicleSettings { HvBatteryCapacityKwh = 17.6 }, ct);

        Assert.Equal(17.6, (await twoCars.GetByVinAsync(second.Vin, ct))!.Settings?.HvBatteryCapacityKwh);
    }

    // Each host has cars of its own: the API tests start many hosts at once, and a plate one of
    // them enters must not show up in another, nor in the cars as the demo starts them.
    [Fact]
    public async Task Repository_ChangesItsOwnCars_NotAnotherHostsOrTheOriginals()
    {
        var ct = TestContext.Current.CancellationToken;
        var host = new DemoVehicleRepository(From(null));
        var otherHost = new DemoVehicleRepository(From(null));
        var car = DemoVehicleRepository.DemoVehicle;
        var plate = car.LicensePlate;

        await host.SetLicensePlateAsync(car.Id, "XX999X", ct);
        await host.SetEquipmentAsync(car.Id, Equipment.SteeringWheelHeating, fitted: false, ct);

        Assert.Equal("XX999X", (await host.GetByVinAsync(car.Vin, ct))!.LicensePlate);
        Assert.Equal(plate, (await otherHost.GetByVinAsync(car.Vin, ct))!.LicensePlate);
        Assert.Equal(car.ConfigJson, (await otherHost.GetByVinAsync(car.Vin, ct))!.ConfigJson);
        Assert.Equal("ZZ123Z", car.LicensePlate);
    }

    // It reports what a real plug-in hybrid does (BType 2), not a plain hybrid's 0.
    [Fact]
    public void SecondCar_IsAPlugInHybridWithoutAChargeTarget()
    {
        var car = DemoVehicleRepository.SecondDemoVehicle;

        Assert.Equal("phev", VehicleTypeHelper.GetVehicleType(car));
        Assert.False(VehicleTypeHelper.SupportsTargetSoc(car));
    }

    // A plug-in hybrid's own capacity is not taken, so the demo sets it as an owner would, to show
    // its kWh figures: the same size its telemetry reports.
    [Fact]
    public async Task SecondCar_HasItsBatterySizeSet_AsItsTelemetryReportsIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var car = DemoVehicleRepository.SecondDemoVehicle;

        var snapshot = await new DemoTelemetryRepository().GetMergedLatestAsync(car.Id, ct);

        Assert.Equal(snapshot!.HvTotalCapacityKwh, car.Settings?.HvBatteryCapacityKwh);
    }
}
