using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Tests;

/// <summary>
/// The frost warning's button: a one-off front defrost a quarter of an hour before the car usually
/// leaves the place it is parked at.
/// </summary>
public sealed class FrostDefrostBookerTests : IDisposable
{
    // A Tuesday evening in Amsterdam; the car usually leaves home at 07:40 (06:40 UTC).
    private static readonly DateTime Now = new(2026, 12, 22, 19, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Departure = new(2026, 12, 23, 6, 40, 0, DateTimeKind.Utc);

    private readonly FakeDepartureSource _departures = new();
    private readonly AppDbContext _db =
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public FrostDefrostBookerTests() => _departures.LeaveOnWeekdays(Now, new TimeOnly(7, 40));

    public void Dispose() => _db.Dispose();

    private FrostDefrostBooker Booker() => new(
        new ClimateScheduleRepository(_db),
        new DepartureLookup(new CommutePlaceRepository(_db), _departures),
        new FixedTimeProvider(Now) { Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam") });

    private async Task<Vehicle> ParkedAtHomeAsync(double latitude = 52.37)
    {
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001", LastParkedAt = Now.AddHours(-1), ParkedLatitude = latitude, ParkedLongitude = 4.89 };
        _db.Vehicles.Add(vehicle);
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);
        _db.CommutePlaces.Add(new CommutePlace { VehicleId = vehicle.Id, Kind = CommutePlaceKind.Home, Latitude = 52.37, Longitude = 4.89 });
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return vehicle;
    }

    [Fact]
    public async Task Pressed_BooksAOneOffFrontDefrostBeforeLeaving()
    {
        var vehicle = await ParkedAtHomeAsync();

        var booking = await Booker().BookAsync(vehicle, 20, TestContext.Current.CancellationToken);

        Assert.Equal(DefrostBookingOutcome.Booked, booking.Outcome);
        var schedule = Assert.Single(await _db.ClimateSchedules.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(Departure.AddMinutes(-15), schedule.NextRunUtc);
        Assert.Equal(new TimeOnly(7, 25), schedule.StartTime);
        Assert.Equal("Europe/Amsterdam", schedule.TimeZoneId);
        Assert.Equal(ClimateScheduleDays.None, schedule.Days);
        Assert.Equal(ClimateScheduleMode.FrontDefrost, schedule.Mode);
        Assert.Equal(20, schedule.DurationMinutes);
        Assert.True(schedule.Enabled);
    }

    [Fact]
    public async Task PressedTwice_BooksOnce()
    {
        var vehicle = await ParkedAtHomeAsync();
        var first = await Booker().BookAsync(vehicle, 10, TestContext.Current.CancellationToken);

        var second = await Booker().BookAsync(vehicle, 10, TestContext.Current.CancellationToken);

        Assert.Equal(DefrostBookingOutcome.AlreadyCovered, second.Outcome);
        Assert.Equal(first.Schedule!.Id, second.Schedule!.Id);
        Assert.Single(await _db.ClimateSchedules.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ACarAwayFromItsPlaces_HasNoDepartureToBookFor()
    {
        var vehicle = await ParkedAtHomeAsync(latitude: 52.10);

        var booking = await Booker().BookAsync(vehicle, 10, TestContext.Current.CancellationToken);

        Assert.Equal(DefrostBookingOutcome.NoDeparture, booking.Outcome);
        Assert.Empty(await _db.ClimateSchedules.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ACarWithAllItsSchedules_GetsNoMore()
    {
        var vehicle = await ParkedAtHomeAsync();
        _db.ClimateSchedules.AddRange(Enumerable.Range(0, ClimateScheduleLimits.MaxPerVehicle)
            .Select(_ => new ClimateSchedule { VehicleId = vehicle.Id, Enabled = false }));
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var booking = await Booker().BookAsync(vehicle, 10, TestContext.Current.CancellationToken);

        Assert.Equal(DefrostBookingOutcome.LimitReached, booking.Outcome);
    }
}
