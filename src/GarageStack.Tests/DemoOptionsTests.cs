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

    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    public void From_WithoutCounters_IsOffUnlessSwitchedOn(string? value, bool expected) =>
        Assert.Equal(expected, DemoOptions.From(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [DemoOptions.WithoutCountersKey] = value })
            .Build()).WithoutCounters);

    // The same car and history either way, so what is worked out can be held against what is counted.
    [Fact]
    public async Task WithoutCounters_TheBevShowsWorkedOutFigures_CloseToTheCountedOnes()
    {
        var ct = TestContext.Current.CancellationToken;
        var counting = new DemoTelemetryRepository();
        var without = new DemoTelemetryRepository(new DemoOptions(SecondVehicle: true, WithoutCounters: true));
        var bev = DemoVehicleRepository.DemoVehicle.Id;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Task<IReadOnlyList<DailyStat>> Days(DemoTelemetryRepository repo, int car) =>
            repo.GetDailyStatsAsync(car, today.AddDays(-60), today.AddDays(-1), TimeZoneInfo.Utc, today, ct);

        var state = (await without.GetCurrentStateAsync(bev, ct))!;
        Assert.True(state is
        {
            MileageOfTheDayCalculated: true, PowerUsageOfDayCalculated: true,
            MileageSinceLastChargeCalculated: true, PowerUsageSinceLastChargeCalculated: true,
        });
        Assert.False((await counting.GetCurrentStateAsync(bev, ct))!.PowerUsageOfDayCalculated);

        var (counted, workedOut) = (await Days(counting, bev), await Days(without, bev));
        Assert.All(counted.Zip(workedOut), pair =>
        {
            Assert.Equal(pair.First.DistanceKm!.Value, pair.Second.DistanceKm!.Value, 0.2);
            // The level is shown in tenths of a point, 0.07 kWh each on this pack.
            Assert.Equal(pair.First.CounterTotal!.Value, pair.Second.CounterTotal!.Value, 0.3);
            Assert.False(pair.Second.EnergyUnknown);
        });

        // The hybrid is left as it is: what it used cannot be read off its battery.
        var hybrid = DemoVehicleRepository.SecondDemoVehicle.Id;
        Assert.Equal(await Days(counting, hybrid), await Days(without, hybrid));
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
