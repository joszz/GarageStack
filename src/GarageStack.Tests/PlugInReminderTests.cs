using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>
/// The reminder to plug in a car left at a saved place below that place's level
/// (<see cref="PlugInReminder"/>), and the Worker's check that sends it once per parking.
/// </summary>
public sealed class PlugInReminderTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 22, 18, 30, 0, DateTimeKind.Utc);

    private readonly FakePushSender _push = new();
    private readonly AppDbContext _db =
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public void Dispose() => _db.Dispose();

    private static CommutePlace Home(int? below = 50) =>
        new() { Kind = CommutePlaceKind.Home, Latitude = 52.37, Longitude = 4.89, RadiusMeters = 250, PlugInBelowPercent = below };

    private static TelemetrySnapshot State(bool? charger, double? soc) =>
        new() { EngineRunning = false, ChargerConnected = charger, EvSocPercent = soc };

    [Fact]
    public void ThePlace_IsTheOneParkedAtThatAsksForAReminder()
    {
        var work = new CommutePlace { Kind = CommutePlaceKind.Work, Latitude = 52.37, Longitude = 4.89, RadiusMeters = 250 };
        var home = Home();

        Assert.Same(home, PlugInReminder.PlaceAt([work, home], 52.3701, 4.8901));
        Assert.Null(PlugInReminder.PlaceAt([work, home], 52.10, 4.89));
        Assert.Null(PlugInReminder.PlaceAt([work, Home(below: null)], 52.37, 4.89));
    }

    [Theory]
    [InlineData(false, 38.0, true)]
    [InlineData(false, 50.0, false)]
    [InlineData(true, 38.0, false)]
    [InlineData(null, 38.0, false)]
    [InlineData(false, null, false)]
    public void ItIsDue_BelowTheLevelWithoutTheCharger(bool? charger, double? soc, bool due) =>
        Assert.Equal(due, PlugInReminder.IsDue(State(charger, soc), Home()));

    private PushNotificationCheckService Service() => new(
        NullLogger<PushNotificationCheckService>.Instance,
        new FakeServiceScopeFactory(),
        _push,
        new VehicleDefaults(TyrePressureThresholds.Default, AlertThresholds.Default, HvBatteryCapacity.Unknown),
        new ParkedDepartures(),
        WorkerLocalizer.Notifications());

    private async Task<Vehicle> LeftAtHomeAsync(string hardware = "EV", int parkedMinutesAgo = 15, string? label = null)
    {
        var ct = TestContext.Current.CancellationToken;
        var vehicle = new Vehicle
        {
            Vin = "FAKEVN00000000001",
            ConfigJson = $$"""{"hw_version":"{{hardware}}"}""",
            LastParkedAt = Now.AddMinutes(-parkedMinutesAgo),
            ParkedLatitude = 52.37,
            ParkedLongitude = 4.89,
        };
        _db.Vehicles.Add(vehicle);
        await _db.SaveChangesAsync(ct);
        var home = Home();
        home.VehicleId = vehicle.Id;
        home.Label = label;
        _db.CommutePlaces.Add(home);
        await _db.SaveChangesAsync(ct);
        return vehicle;
    }

    private Task CheckAsync(Vehicle vehicle, TelemetrySnapshot state) =>
        Service().CheckPlugInAsync(vehicle, state, new CommutePlaceRepository(_db), new NotificationRepository(_db), Now,
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task ACarLeftAtHomeUnplugged_IsReminded()
    {
        var vehicle = await LeftAtHomeAsync();

        await CheckAsync(vehicle, State(charger: false, soc: 38));

        var sent = Assert.Single(_push.Sent);
        Assert.Equal(NotificationCategories.NotPluggedIn, sent.Category);
        Assert.Equal("Not plugged in at home", sent.Title);
        Assert.Equal("The battery is at 38% and the charger is not connected.", sent.Body);
    }

    [Fact]
    public async Task APlaceWithAName_IsCalledByIt()
    {
        var vehicle = await LeftAtHomeAsync(label: "The flat");

        await CheckAsync(vehicle, State(charger: false, soc: 38));

        Assert.Equal("Not plugged in at The flat", Assert.Single(_push.Sent).Title);
    }

    [Fact]
    public async Task WithinTheParkingGrace_ThereIsTimeToPlugIn()
    {
        var vehicle = await LeftAtHomeAsync(parkedMinutesAgo: 5);

        await CheckAsync(vehicle, State(charger: false, soc: 38));

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task APlainHybrid_HasNothingToPlugIn()
    {
        var vehicle = await LeftAtHomeAsync(hardware: "HEV");

        await CheckAsync(vehicle, State(charger: false, soc: 38));

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task OneReminder_PerParking()
    {
        var vehicle = await LeftAtHomeAsync();
        _db.AppNotifications.Add(new AppNotification
        {
            Title = "Not plugged in at home",
            Body = "Earlier",
            Category = NotificationCategories.NotPluggedIn,
            VehicleId = vehicle.Id,
            CreatedAt = Now.AddMinutes(-3),
        });
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await CheckAsync(vehicle, State(charger: false, soc: 38));

        Assert.Empty(_push.Sent);
    }
}
