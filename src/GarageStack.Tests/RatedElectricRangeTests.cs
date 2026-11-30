using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Spread = GarageStack.Core.Helpers.RatedElectricRange.Spread;

namespace GarageStack.Tests;

// #570: a 2025 HS Super Hybrid reported 120 km all week while its battery went from 100 to 17.6 %.
public class RatedElectricRangeTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 22, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ARangeThatStandsStill_WhileTheBatteryEmpties_IsTheRatedOne()
    {
        Assert.True(RatedElectricRange.IsRated(new Spread(118, 120, 17.6, 100)));
    }

    [Theory]
    // A live range follows the battery down.
    [InlineData(30, 160, 17.6, 100)]
    // Too little use to tell: the battery hardly moved.
    [InlineData(120, 120, 80, 100)]
    // A range of zero is an empty battery, not a rated range.
    [InlineData(0, 0, 0, 60)]
    public void AnythingElse_IsLeftAsTheCarReportsIt(double minKm, double maxKm, double minSoc, double maxSoc)
    {
        Assert.False(RatedElectricRange.IsRated(new Spread(minKm, maxKm, minSoc, maxSoc)));
    }

    [Fact]
    public void NoReadings_IsNotRated()
    {
        Assert.False(RatedElectricRange.IsRated(null));
    }

    [Theory]
    [InlineData(120, 17.6, 21)]
    [InlineData(120, 100, 120)]
    [InlineData(120, 0, 0)]
    [InlineData(120, 104, 120)]
    public void TheEstimate_IsTheRatedRangeTimesTheStateOfCharge(double ratedKm, double soc, double expected)
    {
        Assert.Equal(expected, RatedElectricRange.Estimate(ratedKm, soc));
    }

    // ── The repository ──

    private static async Task<(AppDbContext Db, TelemetryRepository Repo, int VehicleId)> SetupAsync(
        params (double Hours, double? RangeKm, double? Soc)[] readings)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync();
        db.TelemetrySnapshots.AddRange(readings.Select(r => new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = Now.AddHours(-r.Hours),
            ElectricRangeKm = r.RangeKm,
            EvSocPercent = r.Soc,
        }));
        await db.SaveChangesAsync();
        var repo = new TelemetryRepository(db, cache: new MemoryCache(new MemoryCacheOptions()), time: new FixedTimeProvider(Now));
        return (db, repo, vehicle.Id);
    }

    [Fact]
    public async Task TheCurrentState_OfACarReportingItsRatedRange_ShowsTheEstimate()
    {
        var ct = TestContext.Current.CancellationToken;
        var (db, repo, vehicleId) = await SetupAsync((72, 120, 100), (30, 120, 60), (1, 120, 17.6));
        await using var _ = db;

        var current = await repo.GetCurrentStateAsync(vehicleId, ct);

        Assert.Equal(21, current!.ElectricRangeKm);
        Assert.True(current.ElectricRangeEstimated);
    }

    [Fact]
    public async Task TheCurrentState_OfACarReportingALiveRange_IsLeftAlone()
    {
        var ct = TestContext.Current.CancellationToken;
        var (db, repo, vehicleId) = await SetupAsync((72, 120, 100), (30, 72, 60), (1, 21, 17.6));
        await using var _ = db;

        var current = await repo.GetCurrentStateAsync(vehicleId, ct);

        Assert.Equal(21, current!.ElectricRangeKm);
        Assert.False(current.ElectricRangeEstimated);
    }

    // Older readings than the lookback say nothing: the car may have been updated since.
    [Fact]
    public async Task OnlyTheLastWeek_Counts()
    {
        var ct = TestContext.Current.CancellationToken;
        var (db, repo, vehicleId) = await SetupAsync((24 * 10, 120, 100), (24 * 9, 120, 20), (1, 120, 90));
        await using var _ = db;

        var current = await repo.GetCurrentStateAsync(vehicleId, ct);

        Assert.Equal(120, current!.ElectricRangeKm);
        Assert.False(current.ElectricRangeEstimated);
    }
}
