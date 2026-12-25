using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Data.Services;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>
/// The Worker's frost warning: the evening before the car usually leaves the place it is parked
/// at, when the forecast goes down to near freezing.
/// </summary>
public sealed class FrostWarningServiceTests : IDisposable
{
    // A Tuesday evening in Amsterdam; the car usually leaves home at 07:40 (06:40 UTC), 11 h 40 min on.
    private static readonly DateTime Now = new(2026, 12, 22, 19, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Departure = new(2026, 12, 23, 6, 40, 0, DateTimeKind.Utc);
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    private readonly FakePushSender _push = new();
    private readonly FakeWeatherClient _weather = new() { TemperatureC = -3, From = Now.Date };
    private readonly FakeDepartureSource _departures = new();
    private readonly FixedTimeProvider _clock = new(Now) { Zone = Amsterdam };
    private readonly AppDbContext _db =
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public FrostWarningServiceTests() => _departures.LeaveOnWeekdays(Now, new TimeOnly(7, 40));

    public void Dispose() => _db.Dispose();

    private WeatherAlertService Service() => new(
        NullLogger<WeatherAlertService>.Instance,
        new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
        _push, _weather, new ParkedDepartures(), WorkerLocalizer.Notifications(), _clock);

    // Parked at home since the drive back, the engine off.
    private async Task<Vehicle> ParkedAtHomeAsync(double latitude = 52.37)
    {
        var ct = TestContext.Current.CancellationToken;
        var vehicle = new Vehicle
        {
            Vin = "FAKEVN00000000001",
            LastParkedAt = Now.AddHours(-1),
            ParkedLatitude = latitude,
            ParkedLongitude = 4.89,
        };
        _db.Vehicles.Add(vehicle);
        await _db.SaveChangesAsync(ct);
        _db.CommutePlaces.Add(new CommutePlace { VehicleId = vehicle.Id, Kind = CommutePlaceKind.Home, Latitude = 52.37, Longitude = 4.89 });
        _db.TelemetrySnapshots.Add(new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = Now.AddHours(-1),
            LastVehicleStateAt = Now.AddHours(-1),
            EngineRunning = false,
        });
        await _db.SaveChangesAsync(ct);
        return vehicle;
    }

    private async Task CheckAsync(Vehicle vehicle) =>
        await Service().CheckFrostAsync(
            vehicle,
            new TelemetryRepository(_db, time: _clock),
            new NotificationRepository(_db),
            new DepartureLookup(new CommutePlaceRepository(_db), _departures),
            new ClimateScheduleRepository(_db),
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task AFrostyNight_BeforeTheUsualDeparture_Warns()
    {
        var vehicle = await ParkedAtHomeAsync();

        await CheckAsync(vehicle);

        var sent = Assert.Single(_push.Sent);
        Assert.Equal(NotificationCategories.FrostWarning, sent.Category);
        Assert.Contains("-3 °C", sent.Body);
        Assert.Contains("15 minutes", sent.Body);
    }

    [Fact]
    public async Task AMildNight_SaysNothing()
    {
        var vehicle = await ParkedAtHomeAsync();
        _weather.TemperatureC = 3;

        await CheckAsync(vehicle);

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task ACarParkedAwayFromItsPlaces_SaysNothing()
    {
        var vehicle = await ParkedAtHomeAsync(latitude: 52.10);

        await CheckAsync(vehicle);

        Assert.Empty(_push.Sent);
        Assert.Empty(_weather.Asked);
    }

    [Fact]
    public async Task ADepartureTooFarAhead_WaitsForTheEvening()
    {
        var vehicle = await ParkedAtHomeAsync();
        _clock.Advance(TimeSpan.FromHours(-4));

        await CheckAsync(vehicle);

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task AScheduleThatAlreadyRunsBeforeLeaving_SaysNothing()
    {
        var vehicle = await ParkedAtHomeAsync();
        _db.ClimateSchedules.Add(new ClimateSchedule { VehicleId = vehicle.Id, Enabled = true, NextRunUtc = Departure.AddMinutes(-20) });
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await CheckAsync(vehicle);

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task OneWarning_PerDeparture()
    {
        var vehicle = await ParkedAtHomeAsync();
        _db.AppNotifications.Add(new AppNotification
        {
            Title = "Frost before you leave",
            Body = "Earlier this evening",
            Category = NotificationCategories.FrostWarning,
            VehicleId = vehicle.Id,
            CreatedAt = Now.AddHours(-2),
        });
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await CheckAsync(vehicle);

        Assert.Empty(_push.Sent);
    }
}
