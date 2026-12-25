using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>Rain on its way to a car parked with a window open, from the forecast for its spot.</summary>
public class WeatherAlertServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 22, 14, 20, 0, DateTimeKind.Utc);

    private readonly FakePushSender _push = new();
    private readonly FakeWeatherClient _weather = new() { TemperatureC = 8, From = Now.Date };

    private WeatherAlertService Service() => new(
        NullLogger<WeatherAlertService>.Instance,
        new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
        _push, _weather, new ParkedDepartures(), WorkerLocalizer.Notifications(), new FixedTimeProvider(Now));

    private static AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    // Parked an hour ago, polled every two and a half minutes for the next ten.
    private static async Task<Vehicle> ParkedAsync(AppDbContext db, bool windowOpen = true, double? lat = 52.37)
    {
        var parkedAt = Now.AddHours(-1);
        var vehicle = new Vehicle
        {
            Vin = "FAKEVN00000000001",
            LastParkedAt = parkedAt,
            ParkedLatitude = lat,
            ParkedLongitude = 4.89,
            ConfigJson = """{"WINDOW":"1111"}""",
        };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        db.TelemetrySnapshots.AddRange(Enumerable.Range(0, 5).Select(i => parkedAt.AddSeconds(150 * i)).Select(at => new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = at,
            LastVehicleStateAt = at,
            EngineRunning = false,
            IsLocked = true,
            RearLeftWindowOpen = windowOpen,
        }));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return vehicle;
    }

    private void RainAt(int hourUtc, double mm = 1.2, int probability = 80) =>
        _weather.Hours[Now.Date.AddHours(hourUtc)] = new WeatherHour(Now.Date.AddHours(hourUtc), 8, mm, probability);

    private async Task CheckAsync(AppDbContext db, Vehicle vehicle) =>
        await Service().CheckVehicleAsync(vehicle, new TelemetryRepository(db, time: new FixedTimeProvider(Now)),
            new NotificationRepository(db), TestContext.Current.CancellationToken);

    [Fact]
    public async Task RainWithinTheHour_OnAnOpenWindow_Warns()
    {
        await using var db = CreateDb();
        var vehicle = await ParkedAsync(db);
        RainAt(15);

        await CheckAsync(db, vehicle);

        var sent = Assert.Single(_push.Sent);
        Assert.Equal(NotificationCategories.RainWindowsOpen, sent.Category);
        Assert.Equal("Rain is forecast within the hour (1.2 mm) and a window is open: rear left", sent.Body);
        Assert.Equal((52.37, 4.89), Assert.Single(_weather.Asked));
    }

    [Fact]
    public async Task RainLaterThanAnHour_WaitsForIt()
    {
        await using var db = CreateDb();
        var vehicle = await ParkedAsync(db);
        RainAt(16);

        await CheckAsync(db, vehicle);

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task ADrizzle_OrAnUnlikelyShower_IsNoNews()
    {
        await using var db = CreateDb();
        var vehicle = await ParkedAsync(db);
        RainAt(14, mm: 0.1);
        RainAt(15, probability: 30);

        await CheckAsync(db, vehicle);

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task WindowsShut_AsksNoForecast()
    {
        await using var db = CreateDb();
        var vehicle = await ParkedAsync(db, windowOpen: false);
        RainAt(14);

        await CheckAsync(db, vehicle);

        Assert.Empty(_push.Sent);
        Assert.Empty(_weather.Asked);
    }

    [Fact]
    public async Task OncePerParking()
    {
        await using var db = CreateDb();
        var vehicle = await ParkedAsync(db);
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Rain on an Open Window",
            Category = NotificationCategories.RainWindowsOpen,
            VehicleId = vehicle.Id,
            CreatedAt = Now.AddMinutes(-30),
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        RainAt(14);

        await CheckAsync(db, vehicle);

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task ACarWithoutAParkedSpot_IsLeftAlone()
    {
        await using var db = CreateDb();
        var vehicle = await ParkedAsync(db, lat: null);
        RainAt(14);

        await CheckAsync(db, vehicle);

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public void FirstWetHour_TakesTheHourNowAndTheNext()
    {
        var hours = Enumerable.Range(0, 24).Select(h => new WeatherHour(Now.Date.AddHours(h), 5, h == 15 ? 2 : 0, h == 15 ? 90 : 0)).ToList();
        var forecast = new WeatherForecast(hours);

        Assert.Equal(15, RainOnOpenWindows.FirstWetHour(forecast, Now)!.StartsAt.Hour);
        Assert.Null(RainOnOpenWindows.FirstWetHour(forecast, Now.AddHours(-2)));
    }
}
