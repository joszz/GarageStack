using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>
/// The warning that a trip was driven with none of the drivers on board
/// (<see cref="DrivenWithoutKnownPhone"/>), and the alert phone fusion sends it through.
/// </summary>
public sealed class DrivenWithoutKnownPhoneTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 22, 19, 0, 0, DateTimeKind.Utc);

    private readonly FakePushSender _push = new();
    private readonly AppDbContext _db =
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public void Dispose() => _db.Dispose();

    private static readonly VehicleDriver[] Drivers =
    [
        new() { Id = 1, Name = "Sam", TrackerIds = ["sam-phone"] },
        new() { Id = 2, Name = "Robin", TrackerIds = ["app:robin", "robin-tablet"] },
    ];

    private static PhoneFusionResult Result(
        string[] onBoard, string[] away, PhoneFusionOutcome outcome = PhoneFusionOutcome.NoMatch) =>
        new([], outcome) { MatchedTrackerIds = onBoard, AwayTrackerIds = away };

    [Fact]
    public void EveryDriverElsewhere_AndNoneOnBoard_IsDue() =>
        Assert.True(DrivenWithoutKnownPhone.IsDue(Drivers, Result(onBoard: [], away: ["sam-phone", "robin-tablet"])));

    [Fact]
    public void APhoneOfNoDriverOnBoard_IsStillNoDriver() =>
        Assert.True(DrivenWithoutKnownPhone.IsDue(Drivers, Result(onBoard: ["visitor"], away: ["sam-phone", "app:robin"])));

    [Fact]
    public void ADriverOnBoard_IsNotDue() =>
        Assert.False(DrivenWithoutKnownPhone.IsDue(Drivers, Result(onBoard: ["app:robin"], away: ["sam-phone", "robin-tablet"])));

    [Fact]
    public void ADriverWhosePhonesSaidNothing_MayHaveDriven() =>
        Assert.False(DrivenWithoutKnownPhone.IsDue(Drivers, Result(onBoard: [], away: ["sam-phone"])));

    [Fact]
    public void WithoutDriversWithPhones_ThereIsNoOneToMiss()
    {
        Assert.False(DrivenWithoutKnownPhone.IsDue([], Result(onBoard: [], away: ["sam-phone"])));
        Assert.False(DrivenWithoutKnownPhone.IsDue([new() { Name = "Alex" }], Result(onBoard: [], away: ["sam-phone"])));
    }

    [Fact]
    public void AFusionThatFailed_SaysNothingAboutWhoWasOnBoard() =>
        Assert.False(DrivenWithoutKnownPhone.IsDue(
            Drivers, Result(onBoard: [], away: ["sam-phone", "robin-tablet"], PhoneFusionOutcome.Failed)));

    [Theory]
    [InlineData(6, true)]
    [InlineData(6.1, false)]
    public void OnlyARecentTrip_IsWarnedAbout(double hoursAgo, bool recent) =>
        Assert.Equal(recent, DrivenWithoutKnownPhone.IsRecent(Now.AddHours(-hoursAgo), Now));

    private async Task<int> CarWithDriversAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        _db.Vehicles.Add(vehicle);
        await _db.SaveChangesAsync(ct);
        foreach (var driver in Drivers)
            _db.VehicleDrivers.Add(new VehicleDriver { VehicleId = vehicle.Id, Name = driver.Name, TrackerIds = [.. driver.TrackerIds] });
        await _db.SaveChangesAsync(ct);
        return vehicle.Id;
    }

    private Task CheckAsync(int vehicleId, PhoneFusionResult result, double endedHoursAgo = 0.5)
    {
        var ended = Now.AddHours(-endedHoursAgo);
        var work = new PhoneFusionWork(7, vehicleId, "[]",
            [new TripPoint(ended.AddMinutes(-20), 52, 5, 40), new TripPoint(ended, 52.1, 5, 40)], null, null, []);
        var alert = new UnknownDriverAlert(NullLogger<UnknownDriverAlert>.Instance, new VehicleDriverRepository(_db), _push,
            WorkerLocalizer.Notifications(), new FixedTimeProvider(Now));
        return alert.CheckAsync(work, result, Now, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ATripWithEveryDriverElsewhere_Warns()
    {
        var vehicleId = await CarWithDriversAsync();

        await CheckAsync(vehicleId, Result(onBoard: [], away: ["sam-phone", "robin-tablet"]));

        var sent = Assert.Single(_push.Sent);
        Assert.Equal(NotificationCategories.UnknownDriver, sent.Category);

        Assert.Equal("Driven without a known phone", sent.Title);
    }

    [Fact]
    public async Task ATripWithADriverOnBoard_SaysNothing()
    {
        var vehicleId = await CarWithDriversAsync();

        await CheckAsync(vehicleId, Result(onBoard: ["sam-phone"], away: ["robin-tablet"], PhoneFusionOutcome.Fused));

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task AnOldTripFusedLate_SaysNothing()
    {
        var vehicleId = await CarWithDriversAsync();

        await CheckAsync(vehicleId, Result(onBoard: [], away: ["sam-phone", "robin-tablet"]), endedHoursAgo: 30);

        Assert.Empty(_push.Sent);
    }
}
