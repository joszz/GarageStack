using System.Globalization;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>
/// The reminder to swap between summer and winter tyres when the coming week turns
/// (<see cref="TyreSeason"/>), and the Worker's check that sends it.
/// </summary>
public sealed class TyreSeasonTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 10, 20, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Spring = new(2026, 3, 20, 9, 0, 0, DateTimeKind.Utc);
    private const double North = 52.37;
    private const double South = -33.87;
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    private readonly FakePushSender _push = new();
    private readonly FakeWeatherClient _weather = new() { TemperatureC = 4, From = Now.Date, Days = 8 };
    private readonly FixedTimeProvider _clock = new(Now) { Zone = Amsterdam };
    private readonly AppDbContext _db =
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public void Dispose() => _db.Dispose();

    private static WeatherForecast Week(params double[] dailyC) =>
        new([.. dailyC.SelectMany((c, day) => Enumerable.Range(0, 24)
            .Select(h => new WeatherHour(Now.Date.AddDays(day).AddHours(h), c, 0, 0)))]);

    [Fact]
    public void TheDailyMeans_AreOfTheWholeDaysAfterToday()
    {
        var means = TyreSeason.DailyMeansC(Week(20, 5, 6, 7, 8, 9, 10), TimeZoneInfo.Utc, Now);

        Assert.Equal([5, 6, 7, 8, 9, 10], means);
    }

    [Fact]
    public void ADayTheForecastOnlyPartlyCovers_IsLeftOut()
    {
        var forecast = new WeatherForecast([.. Week(5, 5, 5).Hours.Take(24 + 24 + 12)]);

        Assert.Equal([5], TyreSeason.DailyMeansC(forecast, TimeZoneInfo.Utc, Now));
    }

    [Theory]
    [InlineData(null, TyreSet.Winter)]
    [InlineData(TyreSet.Summer, TyreSet.Winter)]
    [InlineData(TyreSet.Winter, null)]
    [InlineData(TyreSet.AllSeason, null)]
    public void AColdWeek_AsksForWinterTyres(TyreSet? fitted, TyreSet? suggested) =>
        Assert.Equal(suggested, TyreSeason.Suggest([6.9, 3, 2, 5, 4, 6], fitted, new(2026, 10, 20), North));

    [Theory]
    [InlineData(TyreSet.Winter, TyreSet.Summer)]
    [InlineData(TyreSet.Summer, null)]
    [InlineData(null, null)]
    public void AWarmWeek_AsksForSummerTyres_OnlyFromWinterTyres(TyreSet? fitted, TyreSet? suggested) =>
        Assert.Equal(suggested, TyreSeason.Suggest([7, 9, 11, 12, 10, 8], fitted, new(2026, 3, 20), North));

    // A mild week before Christmas came by in 7 of 12 winters in De Bilt, on days like these.
    [Theory]
    [InlineData("2025-12-05", North, null)]
    [InlineData("2027-02-28", North, null)]
    [InlineData("2027-03-01", North, TyreSet.Summer)]
    [InlineData("2027-06-15", North, TyreSet.Summer)]
    [InlineData("2027-06-15", South, null)]
    [InlineData("2027-08-31", South, null)]
    [InlineData("2027-09-01", South, TyreSet.Summer)]
    [InlineData("2027-12-20", South, TyreSet.Summer)]
    public void AWarmWeek_AsksForSummerTyres_OnlyInSpringAndSummer(string today, double latitude, TyreSet? suggested) =>
        Assert.Equal(suggested, TyreSeason.Suggest(
            [9, 9, 10, 9, 8, 9], TyreSet.Winter, DateOnly.Parse(today, CultureInfo.InvariantCulture), latitude));

    // The cold is what makes the wrong tyres unsafe, whatever the calendar says.
    [Fact]
    public void AColdWeekInSpring_StillAsksForWinterTyres() =>
        Assert.Equal(TyreSet.Winter, TyreSeason.Suggest([2, 3, 4, 3, 5, 6], TyreSet.Summer, new(2027, 3, 29), North));

    [Fact]
    public void AWeekThatDoesNotAgree_OrIsTooShort_AsksForNothing()
    {
        Assert.Null(TyreSeason.Suggest([3, 4, 8, 3, 2, 4], TyreSet.Summer, new(2026, 10, 20), North));
        Assert.Null(TyreSeason.Suggest([3, 4, 3, 2], TyreSet.Summer, new(2026, 10, 20), North));
    }

    private WeatherAlertService Service() => new(
        NullLogger<WeatherAlertService>.Instance,
        new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
        _push, _weather, new ParkedDepartures(), WorkerLocalizer.Notifications(), _clock);

    private async Task<Vehicle> ParkedAsync(TyreSet? fitted)
    {
        var ct = TestContext.Current.CancellationToken;
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001", LastParkedAt = Now.AddHours(-2), ParkedLatitude = 52.37, ParkedLongitude = 4.89 };
        _db.Vehicles.Add(vehicle);
        await _db.SaveChangesAsync(ct);
        if (fitted is not null)
        {
            _db.VehicleTyres.Add(new VehicleTyres { VehicleId = vehicle.Id, Fitted = fitted });
            await _db.SaveChangesAsync(ct);
        }
        return vehicle;
    }

    private Task CheckAsync(Vehicle vehicle) =>
        Service().CheckTyreSeasonAsync(vehicle, new VehicleTyresRepository(_db), new NotificationRepository(_db),
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task AColdWeek_WithSummerTyresOn_Reminds()
    {
        var vehicle = await ParkedAsync(TyreSet.Summer);

        await CheckAsync(vehicle);

        var sent = Assert.Single(_push.Sent);
        Assert.Equal("tyre-season-winter", sent.Category);
        Assert.Equal("Time for winter tyres", sent.Title);
        Assert.Contains("4 °C at the warmest", sent.Body);
    }

    [Fact]
    public async Task AWarmWeekInSpring_WithWinterTyresOn_Reminds()
    {
        _clock.Advance(Spring - Now);
        _weather.From = Spring.Date;
        _weather.TemperatureC = 12;
        var vehicle = await ParkedAsync(TyreSet.Winter);

        await CheckAsync(vehicle);

        var sent = Assert.Single(_push.Sent);
        Assert.Equal("tyre-season-summer", sent.Category);
        Assert.Contains("12 °C at the coldest", sent.Body);
    }

    [Fact]
    public async Task AWarmWeekInAutumn_WithWinterTyresOn_SaysNothing()
    {
        _weather.TemperatureC = 12;
        var vehicle = await ParkedAsync(TyreSet.Winter);

        await CheckAsync(vehicle);

        Assert.Empty(_push.Sent);
    }

    // 07:59 and then 08:00 in Amsterdam, which is two hours ahead of UTC in October.
    [Fact]
    public async Task AtNight_TheReminderWaitsForTheMorning()
    {
        _clock.Advance(new TimeSpan(-3, -1, 0));
        var vehicle = await ParkedAsync(TyreSet.Summer);

        await CheckAsync(vehicle);
        Assert.Empty(_push.Sent);

        _clock.Advance(TimeSpan.FromMinutes(1));
        await CheckAsync(vehicle);
        Assert.Single(_push.Sent);
    }

    [Fact]
    public async Task AllSeasonTyres_AreNeverReminded()
    {
        var vehicle = await ParkedAsync(TyreSet.AllSeason);

        await CheckAsync(vehicle);

        Assert.Empty(_push.Sent);
        Assert.Empty(_weather.Asked);
    }

    [Fact]
    public async Task AReminderIgnored_IsNotRepeatedThatSeason()
    {
        var vehicle = await ParkedAsync(TyreSet.Summer);
        _db.AppNotifications.Add(new AppNotification
        {
            Title = "Time for winter tyres",
            Body = "Earlier",
            Category = "tyre-season-winter",
            VehicleId = vehicle.Id,
            CreatedAt = Now.AddDays(-20),
        });
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await CheckAsync(vehicle);

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public void TheReminders_AreOneTypeWithAButton()
    {
        foreach (var category in new[] { "tyre-season-winter", "tyre-season-summer" })
        {
            Assert.Equal(NotificationCategories.TyreSeason, NotificationCategories.GroupOf(category));
            Assert.Equal([NotificationActions.TyresFitted], NotificationActions.For(category));
        }
    }
}
