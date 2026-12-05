using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace GarageStack.Tests;

// A motorway services area is often mapped as one OSM way tagged amenity=fuel and
// highway=services, so the fuel and the service area layers both fetch it under the same bare id.
public class PoiRepositoryPostgresTests
{
    private const string Source = "overpass";
    private const int CellLat = 104;
    private const int CellLng = 10;

    private static PoiItem Services(string poiType) => new()
    {
        Source = Source,
        PoiType = poiType,
        ExternalId = "way/123456",
        Name = "Services",
        Latitude = 52.1,
        Longitude = 5.1,
        CellLat = CellLat,
        CellLng = CellLng,
    };

    [Fact]
    public async Task OneOsmElement_InTwoLayers_IsStoredInBoth()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);

        foreach (var poiType in new[] { PoiTypePolicy.Fuel, PoiTypePolicy.ServiceArea })
        {
            await using var db = database.CreateContext();
            await new PoiRepository(db, new MemoryCache(new MemoryCacheOptions())).UpsertTileAsync(
                Source, poiType, CellLat, CellLng, [Services(poiType)], TimeSpan.FromDays(7), ct);
        }

        await using var check = database.CreateContext();
        var layers = await check.PoiItems.OrderBy(p => p.PoiType).Select(p => p.PoiType).ToListAsync(ct);
        var cachedTiles = await check.PoiCacheTiles.CountAsync(ct);
        Assert.Equal([PoiTypePolicy.Fuel, PoiTypePolicy.ServiceArea], layers);
        Assert.Equal(2, cachedTiles);
    }

    // What the map reads: capped, so it has to be ordered or EF warns on every start.
    [Fact]
    public async Task TheMapsRead_FindsWhatIsInTheBounds()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var repository = new PoiRepository(db, new MemoryCache(new MemoryCacheOptions()));
        await repository.UpsertTileAsync(
            Source, PoiTypePolicy.Fuel, CellLat, CellLng, [Services(PoiTypePolicy.Fuel)], TimeSpan.FromDays(7), ct);

        var found = await repository.GetPoisInBoundsAsync(Source, PoiTypePolicy.Fuel, 52.0, 5.0, 52.2, 5.2, ct);

        Assert.Equal("way/123456", Assert.Single(found).ExternalId);
    }
}
