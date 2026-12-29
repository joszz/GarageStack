using System.Net;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>What Nominatim answers in different parts of the world, made into towns.</summary>
public class TownLookupTests
{
    private const string Square = """{"type":"Polygon","coordinates":[[[4.8,52.3],[5.0,52.3],[5.0,52.4],[4.8,52.4],[4.8,52.3]]]}""";

    private static async Task<IReadOnlyList<TownArea>> AskAsync(string body, double latitude = 52.35, double longitude = 4.9)
    {
        var client = new NominatimApiClient(
            new FakeHttpClientFactory(new FakeHttpHandler(body)), new GeocodingOptions(), NullLogger<NominatimApiClient>.Instance);
        return (await client.TownAtAsync(latitude, longitude, DateTime.UtcNow, TestContext.Current.CancellationToken))!;
    }

    [Fact]
    public async Task ATownWithABoundary_IsKnownByIt()
    {
        var area = Assert.Single(await AskAsync($$"""
            {"name":"Amsterdam","address":{"city":"Amsterdam","state":"Noord-Holland","ISO3166-2-lvl4":"NL-NH","country_code":"nl"},"geojson":{{Square}}}
            """));

        Assert.Equal(("Amsterdam", "Noord-Holland", "NH", "NL", false), (area.Name, area.Region, area.RegionCode, area.CountryCode, area.IsBox));
        var atlas = new TownAtlas([area]);
        Assert.NotNull(atlas.Find(52.31, 4.81));
        Assert.Null(atlas.Find(52.41, 4.81));
        // Latitude first, unlike GeoJSON.
        Assert.Equal([52.3, 4.8], atlas.Outline(area.TownKey)![0][0]);
    }

    [Fact]
    public async Task APositionTheSimplifiedBoundaryLeavesOut_IsStillInTheTown()
    {
        var areas = await AskAsync($$"""
            {"name":"Amsterdam","address":{"city":"Amsterdam","country_code":"nl"},"geojson":{{Square}}}
            """, latitude: 52.405);

        Assert.Equal([false, true], areas.Select(a => a.IsBox));
        Assert.Equal("Amsterdam", new TownAtlas(areas).Find(52.405, 4.9)?.Name);
    }

    [Theory]
    // A town that is only a point on the map.
    [InlineData("""{"name":"Johannesburg","address":{"city":"Johannesburg","state":"Gauteng","ISO3166-2-lvl4":"ZA-GP","country_code":"za"},"geojson":{"type":"Point","coordinates":[28,-26.2]}}""", "Johannesburg", false)]
    // A quarter answers for the city it is in: its outline is not the city's.
    [InlineData("""{"name":"Wat Ratchabophit","address":{"city":"Bangkok","ISO3166-2-lvl4":"TH-10","country_code":"th"},"geojson":SQUARE}""", "Bangkok", false)]
    // The open country in England is in no town, but in a county, which may hold towns of its own.
    [InlineData("""{"name":"Cumberland","address":{"county":"Cumberland","state":"England","ISO3166-2-lvl4":"GB-ENG","country_code":"gb"},"geojson":SQUARE}""", "Cumberland", true)]
    public async Task WithoutABoundaryOfItsOwn_ATownIsKnownAroundThePosition(string body, string name, bool hasOutline)
    {
        var area = Assert.Single(await AskAsync(body.Replace("SQUARE", Square)));

        Assert.Equal((name, true, hasOutline), (area.Name, area.IsBox, area.OutlineJson is not null));
        var atlas = new TownAtlas([area]);
        Assert.NotNull(atlas.Find(52.38, 4.93));
        Assert.Null(atlas.Find(52.45, 4.9));
    }

    [Fact]
    public async Task TwoTownsOfOneNameInARegion_AreToldApart()
    {
        const string washington = """{"name":"Washington","osm_type":"relation","osm_id":ID,"address":{"town":"Washington","ISO3166-2-lvl4":"US-PA","country_code":"us"},"geojson":SQUARE}""";
        var one = Assert.Single(await AskAsync(washington.Replace("ID", "1").Replace("SQUARE", Square)));
        var other = Assert.Single(await AskAsync(washington.Replace("ID", "2").Replace("SQUARE", Square)));

        Assert.Equal("US|PA|Washington|R1", one.TownKey);
        Assert.NotEqual(one.TownKey, other.TownKey);
        Assert.EndsWith("|R1", TownArea.KeyOf(new string('x', 300), null, null, "US", "R1"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABoundary_BeatsABoxDrawnOverIt()
    {
        var town = Assert.Single(await AskAsync($$"""{"name":"Bath","address":{"town":"Bath","country_code":"gb"},"geojson":{{Square}}}"""));
        // Asked about just outside it: ten kilometres round, over the town too.
        var county = Assert.Single(await AskAsync("""{"name":"Somerset","address":{"county":"Somerset","country_code":"gb"}}""", latitude: 52.42));

        var atlas = new TownAtlas([county, town]);
        Assert.Equal("Bath", atlas.Find(52.39, 4.9)!.Name);
        Assert.Equal("Somerset", atlas.Find(52.41, 4.9)!.Name);
        // Where the car only drove the county will do; where it stopped there may be a village.
        Assert.False(WorldMap.IsUnknown(atlas, 52.45, 4.9, isStop: false));
        Assert.True(WorldMap.IsUnknown(atlas, 52.45, 4.9, isStop: true));
        Assert.False(WorldMap.IsUnknown(atlas, 52.42, 4.9, isStop: true));
    }

    [Theory]
    [InlineData("""{"type":"Polygon","coordinates":"none"}""")]
    [InlineData("""{"type":"Polygon","coordinates":[[[4.8],[5.0],[5.0],[4.8]]]}""")]
    [InlineData("""{"type":"MultiPolygon","coordinates":[[[["a","b"],["a","b"],["a","b"],["a","b"]]]]}""")]
    [InlineData("""{"type":7}""")]
    public async Task AnOddBoundary_IsNone(string geoJson)
    {
        var area = Assert.Single(await AskAsync("""{"name":"Bath","address":{"town":"Bath","country_code":"gb"},"geojson":GEO}""".Replace("GEO", geoJson)));

        Assert.Equal(("Bath", true), (area.Name, area.IsBox));
    }

    [Fact]
    public async Task AQuestionThatFails_IsNotTheSameAsNotBeingAbleToAsk()
    {
        async Task<IReadOnlyList<TownArea>?> AskWithAsync(HttpStatusCode status) =>
            await new NominatimApiClient(new FakeHttpClientFactory(new FakeHttpHandler("oops", status)), new GeocodingOptions(), NullLogger<NominatimApiClient>.Instance)
                .TownAtAsync(52, 5, DateTime.UtcNow, TestContext.Current.CancellationToken);

        Assert.Empty((await AskWithAsync(HttpStatusCode.InternalServerError))!);
        Assert.Null(await AskWithAsync(HttpStatusCode.TooManyRequests));
    }

    [Theory]
    // At sea, and in the outback, where only the state answers.
    [InlineData("""{"error":"Unable to geocode"}""")]
    [InlineData("""{"name":"New South Wales","address":{"state":"New South Wales","country_code":"au"},"geojson":SQUARE}""")]
    public async Task WhereThereIsNoTown_TheAnswerEnds(string body)
    {
        var area = Assert.Single(await AskAsync(body.Replace("SQUARE", Square)));

        Assert.False(area.IsTown);
        Assert.NotNull(area.ExpiresAt);
        Assert.NotNull(new TownAtlas([area]).Find(52.35, 4.9));
    }

    [Fact]
    public async Task ATownInsideAnother_IsTheOneTheCarIsIn()
    {
        var big = Assert.Single(await AskAsync($$"""{"name":"Region","address":{"municipality":"Region","country_code":"nl"},"geojson":{{Square}}}"""));
        var small = Assert.Single(await AskAsync("""
            {"name":"Village","address":{"village":"Village","country_code":"nl"},
             "geojson":{"type":"MultiPolygon","coordinates":[[[[4.88,52.34],[4.92,52.34],[4.92,52.36],[4.88,52.36],[4.88,52.34]]]]}}
            """));

        var atlas = new TownAtlas([big, small]);
        Assert.Equal(("Village", "Region"), (atlas.Find(52.35, 4.9)!.Name, atlas.Find(52.31, 4.81)!.Name));
    }

    [Theory]
    [InlineData("""{"elements":[{"type":"way","id":1}]}""", HttpStatusCode.OK, true)]
    [InlineData("""{"elements":[]}""", HttpStatusCode.OK, false)]
    [InlineData("""{"elements":[],"remark":"runtime error: Query timed out in \"query\" at line 1"}""", HttpStatusCode.OK, null)]
    [InlineData("busy", HttpStatusCode.TooManyRequests, null)]
    [InlineData("oops", HttpStatusCode.InternalServerError, null)]
    public async Task TheCoast_IsAskedOfOverpass(string body, HttpStatusCode status, bool? expected)
    {
        var http = new FakeHttpHandler(body, status);
        var client = new OverpassApiClient(new FakeHttpClientFactory(http), new OverpassOptions(), NullLogger<OverpassApiClient>.Instance);

        Assert.Equal(expected, await client.HasCoastlineAsync([[52.3, 4.8], [52.4, 4.8], [52.4, 5.0]], TestContext.Current.CancellationToken));
        Assert.Contains("52.300+4.800+52.400+4.800", http.LastRequestBody);
    }
}
