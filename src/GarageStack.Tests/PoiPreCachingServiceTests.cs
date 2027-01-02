using System.Net;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Data.Services;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>Which map layers are fetched ahead round each car. Fetching a tile itself is PoiTileFetcherTests' business.</summary>
public sealed class PoiPreCachingServiceTests
{
    private const double Latitude = 52.37;
    private const double Longitude = 4.89;
    private const double RadiusKm = 100;

    private readonly PoiFakeRepository _places = new();
    private readonly RecordingLogger<PoiPreCachingService> _logger = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class OnePass(
        ILogger<PoiPreCachingService> logger, IServiceScopeFactory scopes, OverpassApiClient overpass, OcmApiClient ocm)
        : PoiPreCachingService(logger, scopes, overpass, ocm)
    {
        public Task RunAsync(CancellationToken ct) => RunOnceAsync(ct);
    }

    // Every tile of a layer round the car but the one it stands in: one request, since a second
    // would wait out the pause between two.
    private void LeaveOneTileToFetch(string source, string poiType)
    {
        var standing = TileHelper.CellOf(Latitude, Longitude);
        foreach (var (lat, lng) in TileHelper.ComputeTiles(Latitude, Longitude, RadiusKm).Where(t => t != standing))
            _places.SeedTile(source, poiType, lat, lng);
    }

    private async Task RunAsync(FakeHttpHandler overpass, FakeHttpHandler ocm, string vehicleType, string? ocmKey, bool parkedSomewhere = true)
    {
        var name = Guid.NewGuid().ToString();
        await using var services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(name))
            .AddScoped<IVehicleRepository, VehicleRepository>()
            .AddScoped<ITelemetryRepository>(sp => new TelemetryRepository(sp.GetRequiredService<AppDbContext>()))
            .AddSingleton<IPoiRepository>(_places)
            .BuildServiceProvider();
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Vehicles.Add(new Vehicle { Id = 1, Vin = "FAKEVN00000000001", ConfigJson = $$"""{"hw_version":"{{vehicleType.ToUpperInvariant()}}"}""" });
            if (parkedSomewhere)
                db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = 1, RecordedAt = DateTime.UtcNow, Latitude = Latitude, Longitude = Longitude });
            await db.SaveChangesAsync(Ct);
        }

        await new OnePass(
            _logger, services.GetRequiredService<IServiceScopeFactory>(),
            new OverpassApiClient(new FakeHttpClientFactory(overpass), new OverpassOptions(), NullLogger<OverpassApiClient>.Instance),
            new OcmApiClient(new FakeHttpClientFactory(ocm), new OpenChargeMapOptions { ApiKey = ocmKey }, NullLogger<OcmApiClient>.Instance))
            .RunAsync(Ct);
    }

    private void SeedOverpassLayers(string vehicleType, string? except = null)
    {
        foreach (var poiType in PoiTypePolicy.PreCachedOverpassTypesFor(vehicleType).Where(t => t != except))
            foreach (var (lat, lng) in TileHelper.ComputeTiles(Latitude, Longitude, RadiusKm))
                _places.SeedTile(PoiCacheDefaults.OverpassSource, poiType, lat, lng);
    }

    [Fact]
    public async Task ACarThatCharges_GetsTheChargingStationsRoundIt()
    {
        SeedOverpassLayers("bev");
        LeaveOneTileToFetch(PoiCacheDefaults.OcmSource, PoiCacheDefaults.ChargingPoiType);
        var overpass = new FakeHttpHandler("""{"elements":[]}""");
        var ocm = new FakeHttpHandler("[]");

        await RunAsync(overpass, ocm, "bev", "test-key");

        Assert.Equal(1, ocm.CallCount);
        Assert.Equal(0, overpass.CallCount);
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Information && e.Message.StartsWith("Pre-cached 1 of 1 OCM", StringComparison.Ordinal));
        Assert.DoesNotContain(_logger.Entries, e => e.Message.Contains("FAKEVN00000000001"));
    }

    // A hybrid fills up and never plugs in; a BEV without a key for Open Charge Map has nobody to ask.
    [Theory]
    [InlineData("hev", "test-key")]
    [InlineData("bev", null)]
    public async Task WithoutAUseOrAKeyForThem_NoChargingStationsAreFetched(string vehicleType, string? key)
    {
        SeedOverpassLayers(vehicleType);
        var overpass = new FakeHttpHandler("""{"elements":[]}""");
        var ocm = new FakeHttpHandler("[]");

        await RunAsync(overpass, ocm, vehicleType, key);

        Assert.Equal(0, ocm.CallCount + overpass.CallCount);
    }

    [Fact]
    public async Task AHybrid_GetsTheFuelStationsRoundIt()
    {
        SeedOverpassLayers("hev", except: PoiTypePolicy.Fuel);
        LeaveOneTileToFetch(PoiCacheDefaults.OverpassSource, PoiTypePolicy.Fuel);
        var overpass = new FakeHttpHandler("""{"elements":[]}""");

        await RunAsync(overpass, new FakeHttpHandler("[]"), "hev", null);

        Assert.Equal(1, overpass.CallCount);
        Assert.Contains("fuel", Uri.UnescapeDataString(overpass.LastRequestBody!));
    }

    [Fact]
    public async Task AnUpstreamThatIsDown_IsLogged_AndTheTileLeftForTheNextRound()
    {
        SeedOverpassLayers("bev");
        LeaveOneTileToFetch(PoiCacheDefaults.OcmSource, PoiCacheDefaults.ChargingPoiType);

        await RunAsync(new FakeHttpHandler("{}"), new FakeHttpHandler("oops", HttpStatusCode.InternalServerError), "bev", "test-key");

        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Warning && e.Message.StartsWith("Failed to pre-cache OCM", StringComparison.Ordinal));
        Assert.Contains(_logger.Entries, e => e.Message.StartsWith("Pre-cached 0 of 1 OCM", StringComparison.Ordinal));
        Assert.Equal(0, _places.UpsertCallCount);
    }

    [Fact]
    public async Task ACarNobodyKnowsThePositionOf_IsPassedOver()
    {
        var overpass = new FakeHttpHandler("{}");
        var ocm = new FakeHttpHandler("[]");

        await RunAsync(overpass, ocm, "bev", "test-key", parkedSomewhere: false);

        Assert.Equal(0, ocm.CallCount + overpass.CallCount);
    }
}
