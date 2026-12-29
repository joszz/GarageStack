using System.Net;
using GarageStack.Api.Services;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Data.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

// My world over the real repositories: they share one connection, which the in-memory database of
// the demo does not mind being asked two things at once, and PostgreSQL does.
public class WorldServicePostgresTests
{
    private static readonly DateTime T0 = new(2026, 5, 4, 8, 0, 0, DateTimeKind.Utc);

    private const string Town = """
        {"name":"Northtown","address":{"town":"Northtown","state":"Upstate","ISO3166-2-lvl4":"NL-UP","country_code":"nl"},
         "geojson":{"type":"Polygon","coordinates":[[[4,51],[6,51],[6,53],[4,53],[4,51]]]}}
        """;

    private static RecordedTrip Leg(DateTime start, double from, double to)
    {
        TripPoint[] fixes = [.. Enumerable.Range(0, 11).Select(i => new TripPoint(start.AddMinutes(i), from + (to - from) * i / 10, 5.0, 60))];
        return new RecordedTrip(
            new TripDto(0, start, start.AddMinutes(10), GeoHelper.Haversine(from, 5.0, to, 5.0), fixes.Length, fixes), null, null);
    }

    private static WorldService Service(AppDbContext db, FakeHttpHandler places, FakeHttpHandler coast, IMemoryCache? cache = null)
    {
        var telemetry = new TelemetryRepository(db);
        return new WorldService(
            new WorldRepository(db), new TripRepository(db, telemetry), telemetry, new CommutePlaceRepository(db),
            new NominatimApiClient(new FakeHttpClientFactory(places), new GeocodingOptions(), NullLogger<NominatimApiClient>.Instance),
            new OverpassApiClient(new FakeHttpClientFactory(coast), new OverpassOptions(), NullLogger<OverpassApiClient>.Instance),
            cache ?? new MemoryCache(new MemoryCacheOptions()), TimeProvider.System, NullLogger<WorldService>.Instance);
    }

    [Fact]
    public async Task TripsAreReadOnce_TheirTownLookedUpOnce_AndAJoinFollowed()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001", ConfigJson = """{"hw_version":"EV"}""" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        db.TelemetrySnapshots.AddRange(Enumerable.Range(0, 11).Select(i => new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = T0.AddMinutes(i),
            Latitude = 52 + i / 100.0,
            Longitude = 5,
            Elevation = 10 + 80 * i,
        }));
        await db.SaveChangesAsync(ct);
        var trips = new TripRepository(db, new TelemetryRepository(db));
        await trips.SaveRecordedAsync(vehicle.Id, [Leg(T0, 52.0, 52.1), Leg(T0.AddMinutes(20), 52.1, 52.2)], T0.AddHours(3), ct);
        var (places, coast) = (new FakeHttpHandler(Town), new FakeHttpHandler("""{"elements":[{"type":"way","id":1}]}"""));

        var world = await Service(db, places, coast).GetAsync(vehicle, TimeZoneInfo.Utc, ct);
        Assert.True(world.Areas.Count > 10);
        Assert.Equal((50, 0, true), (world.GridLatitude, world.TripsPending, world.PlacesPending));
        Assert.Empty(world.Towns);
        Assert.Contains(world.Feats, f => f.Kind == WorldFeatKind.Highest);

        // One position for the town, one question about its coast, and then nothing is left to ask.
        Assert.Equal(new WorldLookup(true, 1, true), await Service(db, places, coast).LookUpAsync(vehicle, null, ct));
        Assert.Equal(new WorldLookup(true, 1, true), await Service(db, places, coast).LookUpAsync(vehicle, null, ct));
        Assert.Equal(new WorldLookup(true, 0, false), await Service(db, places, coast).LookUpAsync(vehicle, null, ct));
        Assert.Equal((1, 1), (places.CallCount, coast.CallCount));
        // Its own name, not the reader's: no language goes along.
        Assert.DoesNotContain("accept-language", places.RequestUris[0]);

        world = await Service(db, places, coast).GetAsync(vehicle, TimeZoneInfo.Utc, ct);
        Assert.Equal(("Northtown", "UP", TownVisitKind.Visit), (world.Towns[0].Name, world.Towns[0].RegionCode, world.Towns[0].Kind));
        Assert.False(world.PlacesPending);

        // The two become one: the second's trace goes, and no area is lost.
        var log = await trips.GetLogAsync(vehicle.Id, T0.AddDays(-1), T0.AddDays(1), ct);
        Assert.Equal(TripMergeOutcome.Merged, (await trips.MergeWithNextAsync(vehicle.Id, log[0].Id, ct)).Outcome);
        var joined = await Service(db, places, coast).GetAsync(vehicle, TimeZoneInfo.Utc, ct);
        Assert.Equal(world.Areas.Count, joined.Areas.Count);
        await using var check = database.CreateContext();
        Assert.Single(await new WorldRepository(check).ListTracesAsync(vehicle.Id, ct));
    }

    [Fact]
    public async Task ALookupThatIsRefused_LeavesTheTownForLater()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        await new TripRepository(db, new TelemetryRepository(db)).SaveRecordedAsync(vehicle.Id, [Leg(T0, 52.0, 52.1)], T0.AddHours(1), ct);
        var busy = new FakeHttpHandler("busy", HttpStatusCode.TooManyRequests);

        Assert.Equal(new WorldLookup(true, 0, true), await Service(db, busy, busy).LookUpAsync(vehicle, null, ct));
        Assert.True((await Service(db, busy, busy).GetAsync(vehicle, TimeZoneInfo.Utc, ct)).PlacesPending);
    }

    // An answer that never holds the position asked about, and one that fails every time: either way
    // the questions come to an end, as the map service's rules ask.
    [Theory]
    [InlineData("""{"name":"Faraway","address":{"town":"Faraway","country_code":"nl"},"geojson":{"type":"Polygon","coordinates":[[[1,1],[2,1],[2,2],[1,2],[1,1]]]}}""", HttpStatusCode.OK)]
    [InlineData("oops", HttpStatusCode.InternalServerError)]
    public async Task Lookups_ComeToAnEnd(string body, HttpStatusCode status)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        // Two kilometres: a handful of hexagons.
        await new TripRepository(db, new TelemetryRepository(db)).SaveRecordedAsync(vehicle.Id, [Leg(T0, 52.0, 52.02)], T0.AddHours(1), ct);
        var (places, cache) = (new FakeHttpHandler(body, status), new MemoryCache(new MemoryCacheOptions()));
        var service = Service(db, places, new FakeHttpHandler("""{"elements":[]}"""), cache);

        var rounds = 0;
        while ((await service.LookUpAsync(vehicle, null, ct)).Pending) Assert.True(++rounds < 8);
        Assert.InRange(places.CallCount, 1, 8);
    }

    [Fact]
    public async Task TheFirstChargeAway_IsKept_WhereverHomeGoesNext()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001", ConfigJson = """{"hw_version":"EV"}""" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        void Charge(DateTime at, double latitude) => db.TelemetrySnapshots.AddRange(Enumerable.Range(0, 12).Select(i => new TelemetrySnapshot
        {
            VehicleId = vehicle.Id,
            RecordedAt = at.AddMinutes(10 * i),
            LastChargeStateAt = at.AddMinutes(10 * i),
            IsCharging = i is > 0 and < 11,
            EvSocPercent = 30 + 3 * i,
            Latitude = latitude,
            Longitude = 5,
        }));
        Charge(T0.AddDays(-20), 52.0);
        Charge(T0.AddDays(-10), 52.5);
        await db.SaveChangesAsync(ct);
        await new TripRepository(db, new TelemetryRepository(db)).SaveRecordedAsync(vehicle.Id, [Leg(T0, 52.0, 52.02)], T0.AddHours(1), ct);
        var places = new CommutePlaceRepository(db);
        var home = await places.AddAsync(new CommutePlace { VehicleId = vehicle.Id, Kind = CommutePlaceKind.Home, Latitude = 52, Longitude = 5 }, ct);
        var none = new FakeHttpHandler("{}");

        async Task<DateOnly?> EarnedAsync() => (await Service(db, none, none).GetAsync(vehicle, TimeZoneInfo.Utc, ct))
            .Feats.SingleOrDefault(f => f.Kind == WorldFeatKind.ChargeAway)?.EarnedOn;
        Assert.Equal(DateOnly.FromDateTime(T0.AddDays(-10)), await EarnedAsync());

        // Moving there makes the old home no charge away from home.
        await places.UpdateAsync(vehicle.Id, home.Id, p => p.Latitude = 52.5, ct);
        Assert.Equal(DateOnly.FromDateTime(T0.AddDays(-10)), await EarnedAsync());
    }
}
