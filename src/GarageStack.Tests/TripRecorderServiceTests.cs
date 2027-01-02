using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GarageStack.Tests;

/// <summary>The recorder's round over every car, and what it tells about the trips it saved.</summary>
public sealed class TripRecorderServiceTests : IAsyncDisposable
{
    private static readonly DateTime T0 = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    private readonly FakePushSender _push = new();
    private readonly RecordingLogger<TripRecorderService> _logger = new();
    private readonly FixedTimeProvider _clock = new(new DateTimeOffset(T0.AddHours(1)));
    private readonly ServiceProvider _services;

    public TripRecorderServiceTests()
    {
        var name = Guid.NewGuid().ToString();
        _services = new ServiceCollection()
            .AddLogging()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(name))
            .AddScoped<IVehicleRepository, VehicleRepository>()
            .AddScoped<ITelemetryRepository>(sp => new TelemetryRepository(sp.GetRequiredService<AppDbContext>()))
            .AddScoped<ITripRepository>(sp => new TripRepository(
                sp.GetRequiredService<AppDbContext>(), sp.GetRequiredService<ITelemetryRepository>(), clock: _clock))
            .AddScoped<IFavouriteRouteRepository, FavouriteRouteRepository>()
            .AddSingleton<IPushSender>(_push)
            .AddSingleton(WorkerLocalizer.Notifications())
            .BuildServiceProvider();
    }

    public async ValueTask DisposeAsync() => await _services.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class OnePass(ILogger<TripRecorderService> logger, IServiceScopeFactory scopes, TimeProvider clock)
        : TripRecorderService(logger, scopes, clock)
    {
        public Task RunAsync(CancellationToken ct) => RunOnceAsync(ct);
    }

    private Task RunAsync() => new OnePass(_logger, _services.GetRequiredService<IServiceScopeFactory>(), _clock).RunAsync(Ct);

    private async Task SaveAsync(Action<AppDbContext> add)
    {
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        add(db);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<List<Trip>> SavedAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Trips.AsNoTracking()
            .OrderBy(t => t.VehicleId).ThenBy(t => t.StartedAt).ToListAsync(Ct);
    }

    // A drive north, one fix every five minutes, then parked.
    private static IEnumerable<TelemetrySnapshot> Drive(int vehicleId, DateTime start) =>
        new (int Minute, double Latitude, double Speed)[] { (0, 51.50, 50), (5, 51.55, 50), (10, 51.60, 50), (11, 51.60, 0) }
            .Select(f => new TelemetrySnapshot
            {
                VehicleId = vehicleId,
                RecordedAt = start.AddMinutes(f.Minute),
                Latitude = f.Latitude,
                Longitude = 0.0,
                Speed = f.Speed,
            });

    private static FavouriteRoute Route(bool notify) => new()
    {
        VehicleId = 1,
        Name = "Home to the office",
        StartLatitude = 51.50,
        EndLatitude = 51.60,
        Notify = notify,
    };

    [Fact]
    public async Task EveryCarsFinishedTrips_AreSaved()
    {
        await SaveAsync(db =>
        {
            db.Vehicles.AddRange(new Vehicle { Id = 1, Vin = "FAKEVN00000000001" }, new Vehicle { Id = 2, Vin = "FAKEVN00000000002" });
            db.TelemetrySnapshots.AddRange(Drive(1, T0).Concat(Drive(2, T0.AddMinutes(20))));
        });

        await RunAsync();
        await RunAsync();

        Assert.Equal([(1, T0), (2, T0.AddMinutes(20))], (await SavedAsync()).Select(t => (t.VehicleId, t.StartedAt)));
        Assert.DoesNotContain(_logger.Entries, e => e.Message.Contains("FAKEVN00000000001") || e.Level >= LogLevel.Warning);
    }

    // The first round saves a whole history, which is no news; what comes after it is.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task ATripOnAFavouriteRoute_IsTold_WhenTheRouteAsksForIt_ButNotTheHistory(bool notify, int told)
    {
        await SaveAsync(db =>
        {
            db.Vehicles.Add(new Vehicle { Id = 1, Vin = "FAKEVN00000000001" });
            db.FavouriteRoutes.Add(Route(notify));
            db.TelemetrySnapshots.AddRange(Drive(1, T0.AddMinutes(30)));
        });
        await RunAsync();
        Assert.Single(await SavedAsync());
        Assert.Empty(_push.Sent);

        await SaveAsync(db => db.TelemetrySnapshots.AddRange(Drive(1, T0.AddHours(3))));
        _clock.Advance(TimeSpan.FromHours(2) + TimeSpan.FromMinutes(25));
        await RunAsync();

        Assert.Equal(2, (await SavedAsync()).Count);
        Assert.Equal(told, _push.Sent.Count);
        Assert.All(_push.Sent, s => Assert.Contains("Home to the office", s.Title));
    }
}
