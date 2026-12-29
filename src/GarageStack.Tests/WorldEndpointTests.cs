using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using GarageStack.Api.Endpoints;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

/// <summary>My world on the demo car: read, marked, given photos and put in collections.</summary>
public sealed class WorldEndpointTests : ApiHostTests
{
    private const string World = $"/api/vehicles/{DemoVin}/world";
    private const string TripLog = $"/api/vehicles/{DemoVin}/trips/log";

    // A picture as far as its first bytes tell.
    private static ByteArrayContent Jpeg(int length = 64, string contentType = "image/jpeg")
    {
        var bytes = new byte[length];
        (bytes[0], bytes[1], bytes[2]) = (0xFF, 0xD8, 0xFF);
        return new ByteArrayContent(bytes) { Headers = { ContentType = new MediaTypeHeaderValue(contentType) } };
    }

    private static WorldTown Town(WorldView world, string name) => world.Towns.Single(t => t.Name == name);

    [Fact]
    public async Task TheDemoCar_HasAWorldThatAsksNoMapService()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var world = (await client.GetFromJsonAsync<WorldView>($"{World}?timeZone=Europe/Amsterdam", ct))!;

        Assert.Equal(50, world.GridLatitude);
        Assert.True(world.Areas.Count > 300);
        // Every town the demo drives through is known beforehand.
        Assert.False(world.PlacesPending);
        Assert.Equal(new WorldLookupAnswer(true, 0, false),
            await (await client.PostAsync($"{World}/lookup", null, ct)).Content.ReadFromJsonAsync<WorldLookupAnswer>(ct));
        Assert.Equal(TownVisitKind.Visit, Town(world, "Den Haag").Kind);
        Assert.Equal(TownVisitKind.Passage, Town(world, "Diemen").Kind);
        Assert.NotNull(Town(world, "Den Haag").Outline);
        Assert.Contains(world.Feats, f => f.Kind == WorldFeatKind.Coast);
        Assert.Contains(world.Feats, f => f.Kind == WorldFeatKind.ChargeAway);
        Assert.Equal(3, Assert.Single(world.Collections).TownIds.Count);

        Assert.Equal("world.timeZoneUnknown", await ProblemCodeAsync(await client.GetAsync($"{World}?timeZone=Mars/Olympus", ct), ct));
    }

    // As the page opens: the world and the album are asked for side by side, on a car nobody has looked at yet.
    [Fact]
    public async Task TheFirstQuestions_MayComeAllAtOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var answers = await Task.WhenAll(new[] { World, $"{World}/album", World, $"{World}/trips/19", World }.Select(url => client.GetAsync(url, ct)));

        Assert.All(answers, a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));
    }

    private sealed record WorldLookupAnswer(bool Available, int Found, bool Pending);

    [Fact]
    public async Task ATrip_TellsWhatItAdded_UnlessItIsHidden()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        const long ToDenHaag = 19;

        var news = (await client.GetFromJsonAsync<WorldTripNews>($"{World}/trips/{ToDenHaag}", ct))!;
        Assert.True(news.NewAreas > 0);
        Assert.Contains(news.NewTowns, t => t.Name == "Den Haag");
        Assert.Contains(news.Feats, f => f.Kind == WorldFeatKind.Coast);

        var before = (await client.GetFromJsonAsync<WorldView>(World, ct))!;
        (await client.PutAsJsonAsync($"/api/vehicles/{DemoVin}/trips/{ToDenHaag}/hidden", new { hidden = true }, ct)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{World}/trips/{ToDenHaag}", ct)).StatusCode);
        Assert.True((await client.GetFromJsonAsync<WorldView>(World, ct))!.Areas.Count < before.Areas.Count);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{World}/trips/424242", ct)).StatusCode);
    }

    [Fact]
    public async Task ATown_TakesANoteACorrectionAndAPhoto()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var town = Town((await client.GetFromJsonAsync<WorldView>(World, ct))!, "Diemen");

        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync($"{World}/towns/{town.Id}", new { kind = "visit", note = " Coffee " }, ct)).StatusCode);
        var first = await PhotoIdAsync(await client.PutAsync($"{World}/towns/{town.Id}/photo", Jpeg(), ct), ct);
        var second = await PhotoIdAsync(await client.PutAsync($"{World}/towns/{town.Id}/photo", Jpeg(), ct), ct);

        town = Town((await client.GetFromJsonAsync<WorldView>(World, ct))!, "Diemen");
        Assert.Equal((TownVisitKind.Visit, true, "Coffee", second), (town.Kind, town.KindIsManual, town.Note, town.PhotoId));
        var photo = await client.GetAsync($"{World}/photos/{second}", ct);
        Assert.Equal("image/jpeg", photo.Content.Headers.ContentType!.MediaType);
        // The one it replaced is gone.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{World}/photos/{first}", ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{World}/towns/{town.Id}/photo", ct)).StatusCode);
        Assert.Null(Town((await client.GetFromJsonAsync<WorldView>(World, ct))!, "Diemen").PhotoId);

        Assert.Equal("world.noteTooLong", await ProblemCodeAsync(
            await client.PutAsJsonAsync($"{World}/towns/{town.Id}", new { note = new string('x', 501) }, ct), ct));
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"{World}/towns/999999", new { note = "x" }, ct)).StatusCode);
    }

    [Fact]
    public async Task APhoto_IsAPictureOfAtMostAMegabyte_WhateverItSaysItIs()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        const string photo = $"{World}/album/19/photo";

        var script = new ByteArrayContent("<script>alert(1)</script>"u8.ToArray()) { Headers = { ContentType = new("image/jpeg") } };
        Assert.Equal("world.photoInvalid", await ProblemCodeAsync(await client.PutAsync(photo, script, ct), ct));
        Assert.Equal("world.photoTooLarge", await ProblemCodeAsync(await client.PutAsync(photo, Jpeg(WorldLimits.PhotoMaxBytes + 1), ct), ct));
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsync($"{World}/album/424242/photo", Jpeg(), ct)).StatusCode);
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }, "image/png")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x45, 0x42, 0x50, 0 }, "image/webp")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x41, 0x56, 0x45, 0 }, null)]
    [InlineData(new byte[] { }, null)]
    public void APicture_IsKnownByItsFirstBytes(byte[] content, string? type) => Assert.Equal(type, WorldEndpoints.ImageTypeOf(content));

    [Fact]
    public async Task TheAlbum_FillsItself_AndHasTheStarredTrips_NamedAndStyledByTheDriver()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var album = (await client.GetFromJsonAsync<WorldAlbum>($"{World}/album", ct))!;
        var starred = (await client.GetFromJsonAsync<List<TripLogEntry>>(TripLog, ct))!.Where(t => t.IsFavourite).Select(t => t.Id);
        Assert.Subset(album.Stamps.Select(s => s.TripId).ToHashSet(), starred.ToHashSet());
        Assert.Contains(album.Stamps, s => s.Reason == StampReason.FirstVisit && !starred.Contains(s.TripId));
        var coast = album.Stamps.Single(s => s.TripId == 19);
        Assert.Equal(("First beach of the year", "Den Haag", "ZH", StampStyle.Coast), (coast.Title, coast.Town, coast.RegionCode, coast.Style));
        Assert.True(coast.Route.Count is > 4 and <= 2 * WorldLimits.RoutePoints);
        Assert.DoesNotContain(StampStyle.Mountain, album.Styles);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync($"{World}/album/19", new { title = "Herring", style = "night" }, ct)).StatusCode);
        var changed = (await client.GetFromJsonAsync<WorldAlbum>($"{World}/album", ct))!.Stamps.Single(s => s.TripId == 19);
        Assert.Equal(("Herring", StampStyle.Night, StampStyle.Coast), (changed.Title, changed.Style, changed.EarnedStyle));

        // No mountains in the Netherlands.
        Assert.Equal("world.styleNotEarned", await ProblemCodeAsync(await client.PutAsJsonAsync($"{World}/album/19", new { style = "mountain" }, ct), ct));
        Assert.Equal("world.titleTooLong", await ProblemCodeAsync(await client.PutAsJsonAsync($"{World}/album/19", new { title = new string('x', 41) }, ct), ct));
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"{World}/album/424242", new { title = "x" }, ct)).StatusCode);
    }

    [Fact]
    public async Task AStampTakenOut_StaysOut_UntilItsTripIsStarred()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        async Task<WorldStamp?> StampAsync(long id) =>
            (await client.GetFromJsonAsync<WorldAlbum>($"{World}/album", ct))!.Stamps.SingleOrDefault(s => s.TripId == id);

        // Trip 19 has a star, a title and a reason of its own.
        Assert.Equal(StampReason.FirstVisit, (await StampAsync(19))!.Reason);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{World}/album/19", ct)).StatusCode);
        Assert.Null(await StampAsync(19));
        Assert.False((await client.GetFromJsonAsync<List<TripLogEntry>>(TripLog, ct))!.Single(t => t.Id == 19).IsFavourite);

        (await client.PutAsJsonAsync($"/api/vehicles/{DemoVin}/trips/19/favourite", new { favourite = true }, ct)).EnsureSuccessStatusCode();
        var back = (await StampAsync(19))!;
        Assert.Equal(("First beach of the year", StampReason.FirstVisit), (back.Title, back.Reason));

        // Without the star it goes again, unless the driver made something of the stamp meanwhile.
        (await client.PutAsJsonAsync($"{World}/album/19", new { title = "Herring" }, ct)).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync($"/api/vehicles/{DemoVin}/trips/19/favourite", new { favourite = false }, ct)).EnsureSuccessStatusCode();
        Assert.Equal("Herring", (await StampAsync(19))?.Title);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{World}/album/424242", ct)).StatusCode);
    }

    [Fact]
    public async Task ACollection_IsMadeChangedAndRemoved()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var world = (await client.GetFromJsonAsync<WorldView>(World, ct))!;
        int[] towns = [Town(world, "Haarlem").Id, Town(world, "Delft").Id];

        var made = (await (await client.PostAsJsonAsync($"{World}/collections", new { name = " Old towns ", townIds = towns }, ct))
            .Content.ReadFromJsonAsync<WorldCollection>(ct))!;
        Assert.Equal("Old towns", made.Name);
        (await client.PutAsJsonAsync($"{World}/collections/{made.Id}", new { name = "Haarlem only", townIds = towns[..1] }, ct)).EnsureSuccessStatusCode();
        var saved = (await client.GetFromJsonAsync<WorldView>(World, ct))!.Collections.Single(c => c.Id == made.Id);
        Assert.Equal(("Haarlem only", towns[0]), (saved.Name, Assert.Single(saved.TownIds)));

        Assert.Equal("world.collectionNameRequired", await ProblemCodeAsync(await client.PostAsJsonAsync($"{World}/collections", new { name = " " }, ct), ct));
        Assert.Equal("world.townUnknown", await ProblemCodeAsync(await client.PostAsJsonAsync($"{World}/collections", new { name = "x", townIds = new[] { 999999 } }, ct), ct));
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{World}/collections/{made.Id}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{World}/collections/{made.Id}", ct)).StatusCode);
    }

    [Fact]
    public async Task TheExport_HasWhatTheDriverAdded()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        using var zip = new ZipArchive(await client.GetStreamAsync("/api/export", ct));
        using var added = JsonDocument.Parse(zip.GetEntry($"vehicles/{DemoVin}/my-world.json")!.Open());
        var photoId = added.RootElement.GetProperty("album").EnumerateArray()
            .Select(s => s.GetProperty("photoId")).Single(p => p.ValueKind == JsonValueKind.Number).GetInt32();
        Assert.True(zip.GetEntry($"vehicles/{DemoVin}/my-world/{photoId}.jpg")!.Length > 1000);
    }

    private static async Task<int> PhotoIdAsync(HttpResponseMessage response, CancellationToken ct) =>
        (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("photoId").GetInt32();
}
