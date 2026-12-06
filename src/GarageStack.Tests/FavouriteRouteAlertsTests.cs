using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

public class FavouriteRouteAlertsTests : IAsyncDisposable
{
    private static readonly DateTime Now = new(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc);

    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly FakePushSender _push = new();
    private readonly FavouriteRouteAlerts _alerts;
    private readonly TripRepository _trips;
    private readonly FavouriteRouteRepository _routes;
    private int _vehicleId;

    public FavouriteRouteAlertsTests()
    {
        _alerts = new FavouriteRouteAlerts(NullLogger.Instance, _push, WorkerLocalizer.Notifications());
        _trips = new TripRepository(_db, new TelemetryRepository(_db));
        _routes = new FavouriteRouteRepository(_db);
    }

    public ValueTask DisposeAsync() => _db.DisposeAsync();

    // From home in Amsterdam to the office in Utrecht, ending this many minutes ago.
    private static RecordedTrip Run(int minutes, int endedMinutesAgo, double toLatitude = 52.0907)
    {
        var end = Now.AddMinutes(-endedMinutesAgo);
        var start = end.AddMinutes(-minutes);
        TripPoint[] fixes =
        [
            new(start, 52.3676, 4.9041, 40),
            new(start.AddMinutes(minutes / 2.0), 52.2, 5.0, 90),
            new(end, toLatitude, 5.1215, 30),
        ];
        return new RecordedTrip(new TripDto(0, start, end, 45, fixes.Length, fixes), null, null);
    }

    private async Task<IReadOnlyList<TripLogEntry>> SeedAsync(bool notify, params RecordedTrip[] runs)
    {
        var ct = TestContext.Current.CancellationToken;
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        _db.Vehicles.Add(vehicle);
        await _db.SaveChangesAsync(ct);
        _vehicleId = vehicle.Id;
        await _routes.AddAsync(new FavouriteRoute
        {
            VehicleId = _vehicleId,
            Name = "Home to the office",
            StartLatitude = 52.3676,
            StartLongitude = 4.9041,
            EndLatitude = 52.0907,
            EndLongitude = 5.1215,
            Notify = notify,
        }, ct);
        await _trips.SaveRecordedAsync(_vehicleId, runs, Now, ct);
        return await _trips.GetLogAsync(_vehicleId, Now.AddDays(-30), Now, ct);
    }

    private Task TellAsync(IReadOnlyList<TripLogEntry> saved) =>
        _alerts.TripsSavedAsync(_vehicleId, saved, Now, _routes, _trips, TestContext.Current.CancellationToken);

    [Fact]
    public async Task ARun_IsToldWithItsTime_AgainstTheUsualOfTheOtherRuns()
    {
        var log = await SeedAsync(notify: true, Run(30, 3 * 24 * 60), Run(28, 2 * 24 * 60), Run(25, 5));

        await TellAsync([log[^1]]);

        var sent = Assert.Single(_push.Sent);
        Assert.Equal("Home to the office: 25 min", sent.Title);
        // The usual of 30 and 28 is 29.
        Assert.Equal("4 min faster than usual (29 min).", sent.Body);
        Assert.Equal(NotificationCategories.FavouriteRoute, sent.Category);
    }

    [Fact]
    public async Task NothingIsTold_ForARouteThatDoesNotAsk_AnOldTrip_OrATripElsewhere()
    {
        var quiet = await SeedAsync(notify: false, Run(25, 5));
        await TellAsync(quiet);
        Assert.Empty(_push.Sent);

        // A trip saved two hours after it ended (the Worker was down), and one to somewhere else.
        await using var other = new FavouriteRouteAlertsTests();
        var log = await other.SeedAsync(notify: true, Run(25, 120), Run(20, 5, toLatitude: 51.5));
        await other.TellAsync(log);
        Assert.Empty(other._push.Sent);
    }

    [Theory]
    [InlineData(25 * 60, null, "The first run of this favourite route.")]
    [InlineData(29 * 60 + 20, 29 * 60, "About as long as usual (29 min).")]
    [InlineData(33 * 60, 29 * 60, "4 min slower than usual (29 min).")]
    [InlineData(80 * 60, 75 * 60, "5 min slower than usual (1 h 15 min).")]
    public void TheBody_ComparesInWholeMinutes(int seconds, int? usual, string expected)
    {
        Assert.Equal(expected, _alerts.Body(seconds, usual));
    }
}
