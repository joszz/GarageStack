using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Data.Services;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>
/// The warning that the charge is short of what the day's drives usually use
/// (<see cref="ChargeForTomorrow"/>), and the Worker's check that sends it the evening before the
/// car usually leaves.
/// </summary>
public sealed class ChargeForTomorrowTests : IDisposable
{
    // A Tuesday evening in Amsterdam; the car usually leaves home at 07:40 (06:40 UTC), 11 h 40 min on.
    private static readonly DateTime Now = new(2026, 12, 22, 19, 0, 0, DateTimeKind.Utc);
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    private readonly FakePushSender _push = new();
    private readonly FakeDepartureSource _departures = new();
    private readonly FakeChargeUseSource _uses = new();
    private readonly AppDbContext _db =
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public ChargeForTomorrowTests()
    {
        _departures.LeaveOnWeekdays(Now, new TimeOnly(7, 40));
        // Seven Wednesdays of two drives using 28 points between them, and one long day out.
        foreach (var weeksAgo in Enumerable.Range(1, 7))
            _uses.Day(Wednesday(weeksAgo), 15, 13);
        _uses.Day(Wednesday(8), 40);
    }

    public void Dispose() => _db.Dispose();

    // 08:00 in Amsterdam on the Wednesday that many weeks before the coming one.
    private static DateTime Wednesday(int weeksAgo) => new DateTime(2026, 12, 23, 7, 0, 0, DateTimeKind.Utc).AddDays(-7 * weeksAgo);

    private static TelemetrySnapshot State(bool? charger, double? soc) =>
        new() { EngineRunning = false, ChargerConnected = charger, EvSocPercent = soc };

    [Fact]
    public void ATripsUse_IsWhatTheChargeFellBy()
    {
        var trip = Entry(start: 80, end: 64);

        Assert.Equal(16, ChargeForTomorrow.UseOf(trip)!.UsedPercent);
        Assert.Equal(0, ChargeForTomorrow.UseOf(Entry(start: 60, end: 61))!.UsedPercent);
        Assert.Null(ChargeForTomorrow.UseOf(Entry(start: 80, end: null)));
        Assert.Null(ChargeForTomorrow.UseOf(Entry(start: 80, end: 64) with { IsHidden = true }));
    }

    private static TripLogEntry Entry(double? start, double? end) => new(
        1, Now.AddDays(-1), Now.AddDays(-1).AddMinutes(30), 20, 52.37, 4.89, 52.1, 5.1, null, null, null, null, null, null,
        BatteryStartSocPercent: start, BatteryEndSocPercent: end);

    [Fact]
    public void TheUsualUse_IsADaysDrivesThatThreeInFourStayUnder()
    {
        Assert.Equal(28, ChargeForTomorrow.UsualUsePercent(_uses.Uses, DayOfWeek.Wednesday, Amsterdam, Now));
    }

    [Fact]
    public void AWeekdayWithFewDaysOfDriving_HasNoUsualUse()
    {
        Assert.Null(ChargeForTomorrow.UsualUsePercent(_uses.Uses, DayOfWeek.Thursday, Amsterdam, Now));
        Assert.Null(ChargeForTomorrow.UsualUsePercent(_uses.Uses.Take(4), DayOfWeek.Wednesday, Amsterdam, Now));
    }

    [Fact]
    public void DaysBeforeTheWeeksLookedAt_DoNotCount()
    {
        var old = new FakeChargeUseSource();
        foreach (var weeksAgo in Enumerable.Range(9, 4))
            old.Day(Wednesday(weeksAgo), 30);

        Assert.Null(ChargeForTomorrow.UsualUsePercent(old.Uses, DayOfWeek.Wednesday, Amsterdam, Now));
    }

    [Theory]
    [InlineData(false, 37.0, true)]
    [InlineData(false, 38.0, false)]
    [InlineData(true, 20.0, false)]
    [InlineData(null, 20.0, false)]
    [InlineData(false, null, false)]
    public void ItIsShort_BelowTheUsualUseAndTheReserveWithoutTheCharger(bool? charger, double? soc, bool shortOfIt) =>
        Assert.Equal(shortOfIt, ChargeForTomorrow.IsShort(State(charger, soc), usualUsePercent: 28));

    private PushNotificationCheckService Service(DateTime now) => new(
        NullLogger<PushNotificationCheckService>.Instance,
        new FakeServiceScopeFactory(),
        _push,
        new VehicleDefaults(TyrePressureThresholds.Default, AlertThresholds.Default, HvBatteryCapacity.Unknown),
        new ParkedDepartures(),
        WorkerLocalizer.Notifications(),
        new FixedTimeProvider(now) { Zone = Amsterdam });

    private async Task<Vehicle> ParkedAtHomeAsync(string hardware = "EV")
    {
        var ct = TestContext.Current.CancellationToken;
        var vehicle = new Vehicle
        {
            Vin = "FAKEVN00000000001",
            ConfigJson = $$"""{"hw_version":"{{hardware}}"}""",
            LastParkedAt = Now.AddHours(-1),
            ParkedLatitude = 52.37,
            ParkedLongitude = 4.89,
        };
        _db.Vehicles.Add(vehicle);
        await _db.SaveChangesAsync(ct);
        _db.CommutePlaces.Add(new CommutePlace { VehicleId = vehicle.Id, Kind = CommutePlaceKind.Home, Latitude = 52.37, Longitude = 4.89 });
        await _db.SaveChangesAsync(ct);
        return vehicle;
    }

    private Task CheckAsync(Vehicle vehicle, TelemetrySnapshot state, DateTime? now = null) =>
        Service(now ?? Now).CheckChargeForDepartureAsync(
            vehicle, state, new DepartureLookup(new CommutePlaceRepository(_db), _departures), _uses,
            new NotificationRepository(_db), now ?? Now, TestContext.Current.CancellationToken);

    private async Task SentEarlierAsync(Vehicle vehicle, string category, DateTime at)
    {
        _db.AppNotifications.Add(new AppNotification
        {
            Title = "Earlier",
            Body = "Earlier",
            Category = category,
            VehicleId = vehicle.Id,
            CreatedAt = at,
        });
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ShortOfTheUsualUse_TheEveningBefore_Warns()
    {
        var vehicle = await ParkedAtHomeAsync();

        await CheckAsync(vehicle, State(charger: false, soc: 30));

        var sent = Assert.Single(_push.Sent);
        Assert.Equal(NotificationCategories.ChargeForDeparture, sent.Category);
        Assert.Equal("Charge before you leave", sent.Title);
        Assert.Contains("about 28%", sent.Body);
        Assert.Contains("at 30%", sent.Body);
        Assert.Contains("7:40", sent.Body);
    }

    [Fact]
    public async Task ChargeEnough_SaysNothing()
    {
        var vehicle = await ParkedAtHomeAsync();

        await CheckAsync(vehicle, State(charger: false, soc: 45));

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task PluggedIn_SaysNothing()
    {
        var vehicle = await ParkedAtHomeAsync();

        await CheckAsync(vehicle, State(charger: true, soc: 30));

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task TooLongBeforeTheDeparture_WaitsForTheEvening()
    {
        var vehicle = await ParkedAtHomeAsync();

        await CheckAsync(vehicle, State(charger: false, soc: 30), now: Now.AddHours(-4));

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task APlainHybrid_HasNothingToCharge()
    {
        var vehicle = await ParkedAtHomeAsync(hardware: "HEV");

        await CheckAsync(vehicle, State(charger: false, soc: 30));

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task OneWarning_PerDeparture()
    {
        var vehicle = await ParkedAtHomeAsync();
        await SentEarlierAsync(vehicle, NotificationCategories.ChargeForDeparture, Now.AddMinutes(-30));

        await CheckAsync(vehicle, State(charger: false, soc: 30));

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task AfterAReminderToPlugIn_ThisParking_SaysNothingMore()
    {
        var vehicle = await ParkedAtHomeAsync();
        await SentEarlierAsync(vehicle, NotificationCategories.NotPluggedIn, Now.AddMinutes(-45));

        await CheckAsync(vehicle, State(charger: false, soc: 30));

        Assert.Empty(_push.Sent);
    }

    private sealed class FakeChargeUseSource : IChargeUseSource
    {
        public List<TripChargeUse> Uses { get; } = [];

        // Drives a quarter of an hour apart from startUtc, each using the points given.
        public void Day(DateTime startUtc, params double[] used) =>
            Uses.AddRange(used.Select((points, i) => new TripChargeUse(startUtc.AddMinutes(15 * i), points)));

        public Task<IReadOnlyList<TripChargeUse>> ChargeUseAsync(
            int vehicleId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TripChargeUse>>([.. Uses.Where(u => u.StartedAtUtc >= fromUtc && u.StartedAtUtc < toUtc)]);
    }
}
