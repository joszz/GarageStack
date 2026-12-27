using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Data.Services;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Tests;

/// <summary>
/// The parked car's next usual departure, kept so the checks that ask every few minutes do not
/// read eight weeks of trips each time.
/// </summary>
public sealed class ParkedDeparturesTests : IDisposable
{
    // A Tuesday evening; the car usually leaves home at 07:40 in Amsterdam, 06:40 UTC.
    private static readonly DateTime Now = new(2026, 12, 22, 19, 0, 0, DateTimeKind.Utc);
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    private sealed class CountingSource(IDepartureSource inner) : IDepartureSource
    {
        public int Reads { get; private set; }

        public Task<IReadOnlyList<DateTime>> DeparturesAsync(
            CommutePlace place, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
        {
            Reads++;
            return inner.DeparturesAsync(place, fromUtc, toUtc, ct);
        }
    }

    private readonly AppDbContext _db =
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly CountingSource _source;
    private readonly ParkedDepartures _departures = new();

    private readonly Vehicle _vehicle = new()
    {
        Id = 1,
        Vin = "FAKEVN00000000001",
        LastParkedAt = Now.AddHours(-1),
        ParkedLatitude = 52.37,
        ParkedLongitude = 4.89,
    };

    public ParkedDeparturesTests()
    {
        var usual = new FakeDepartureSource();
        usual.LeaveOnWeekdays(Now, new TimeOnly(7, 40));
        _source = new CountingSource(usual);
        _db.CommutePlaces.Add(new CommutePlace { VehicleId = 1, Kind = CommutePlaceKind.Home, Latitude = 52.37, Longitude = 4.89 });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private Task<NextDeparture?> AskAsync(TimeSpan later) =>
        _departures.NextAsync(_vehicle, new DepartureLookup(new CommutePlaceRepository(_db), _source), Amsterdam, Now + later,
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task ACarThatStandsStill_IsLookedUpOnceAnHour()
    {
        var first = await AskAsync(TimeSpan.Zero);
        for (var minutes = 5; minutes < 60; minutes += 5)
            Assert.Equal(first, await AskAsync(TimeSpan.FromMinutes(minutes)));

        Assert.Equal(new DateTime(2026, 12, 23, 6, 40, 0, DateTimeKind.Utc), first!.DepartureUtc);
        Assert.Equal(1, _source.Reads);

        await AskAsync(TimeSpan.FromHours(1));
        Assert.Equal(2, _source.Reads);
    }

    [Fact]
    public async Task ParkedAgain_OrSomewhereElse_ItIsLookedUpAtOnce()
    {
        Assert.NotNull(await AskAsync(TimeSpan.Zero));

        _vehicle.LastParkedAt = Now.AddMinutes(10);
        Assert.NotNull(await AskAsync(TimeSpan.FromMinutes(15)));
        Assert.Equal(2, _source.Reads);

        // Away from the saved place: no routine to go by.
        _vehicle.ParkedLatitude = 52.10;
        Assert.Null(await AskAsync(TimeSpan.FromMinutes(20)));
    }

    [Fact]
    public async Task EachCar_HasItsOwn()
    {
        await AskAsync(TimeSpan.Zero);
        _vehicle.Id = 2;

        Assert.Null(await AskAsync(TimeSpan.FromMinutes(1)));
    }
}
