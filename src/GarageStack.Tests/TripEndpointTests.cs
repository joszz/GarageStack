using System.Net;
using System.Text.Json;
using GarageStack.Api.Endpoints;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

/// <summary>
/// The trip endpoints end to end: elevation, commute places, hiding, joining, starring and
/// editing trips, favourite routes, daily stats, and the positions phones and Dawarich add.
/// </summary>
public sealed class TripEndpointTests : ApiHostTests
{
    // Through the whole stack: a demo trip's elevation profile is its own fixes' heights, in its
    // time span, and a trip the car does not have has none.
    [Fact]
    public async Task TripElevation_IsTheTripsOwnProfile_AndUnknownTripsHaveNone()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var vin = (await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct))[0].GetProperty("vin").GetString();
        var logUrl = $"/api/vehicles/{vin}/trips/log?from={DateTimeOffset.UtcNow.AddDays(-60):O}&to={DateTimeOffset.UtcNow:O}"
            .Replace("+", "%2B", StringComparison.Ordinal);
        var trip = (await client.GetFromJsonAsync<List<TripLogEntry>>(logUrl, ct))![0];

        var heights = await client.GetFromJsonAsync<List<ElevationReading>>($"/api/vehicles/{vin}/trips/{trip.Id}/elevation", ct);
        var missing = await client.GetAsync($"/api/vehicles/{vin}/trips/999999/elevation", ct);

        Assert.NotNull(heights);
        Assert.True(heights.Count > 1);
        Assert.All(heights, h => Assert.InRange(h.RecordedAt, trip.StartedAt, trip.EndedAt));
        Assert.Equal(heights.OrderBy(h => h.RecordedAt), heights);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    // Through the whole stack: the demo starts with places that label some of its trips; with those
    // removed, setting home and work labels an unclassified demo trip between them straight away, a
    // second home is refused, and removing them takes the label off again.
    [Fact]
    public async Task CommutePlaces_LabelTheTripBetweenThem_AndRemovingThemUndoesIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var vehicles = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
        var vin = vehicles[0].GetProperty("vin").GetString();
        // The demo ZS EV takes a charge target, so its list entry says so.
        Assert.True(vehicles[0].GetProperty("supportsTargetSoc").GetBoolean());
        var logUrl = $"/api/vehicles/{vin}/trips/log?from={DateTimeOffset.UtcNow.AddDays(-60):O}&to={DateTimeOffset.UtcNow:O}"
            .Replace("+", "%2B", StringComparison.Ordinal);
        async Task<TripLogEntry> EntryAsync(long id) =>
            (await client.GetFromJsonAsync<List<TripLogEntry>>(logUrl, ct))!.Single(e => e.Id == id);
        var placesUrl = $"/api/vehicles/{vin}/commute-places";

        // The seeded places labelled the demo's trips at start, and removing them takes that off.
        var seeded = (await client.GetFromJsonAsync<List<CommutePlaceDto>>(placesUrl, ct))!;
        Assert.Contains(seeded, p => p.Kind == CommutePlaceKind.Other);
        Assert.Contains((await client.GetFromJsonAsync<List<TripLogEntry>>(logUrl, ct))!, e => e.PurposeIsAutomatic);
        foreach (var place in seeded)
            await client.DeleteAsync($"{placesUrl}/{place.Id}", ct);
        Assert.DoesNotContain((await client.GetFromJsonAsync<List<TripLogEntry>>(logUrl, ct))!, e => e.PurposeIsAutomatic);

        var open = (await client.GetFromJsonAsync<List<TripLogEntry>>(logUrl, ct))!.First(e => e.Purpose is null);

        var home = await (await client.PostAsJsonAsync(placesUrl,
            new { kind = "home", latitude = open.StartLatitude, longitude = open.StartLongitude }, ct))
            .Content.ReadFromJsonAsync<CommutePlaceChange>(ct);
        var work = await (await client.PostAsJsonAsync(placesUrl,
            new { kind = "work", label = "Office", latitude = open.EndLatitude, longitude = open.EndLongitude, radiusMeters = 300 }, ct))
            .Content.ReadFromJsonAsync<CommutePlaceChange>(ct);
        var secondHome = await client.PostAsJsonAsync(placesUrl,
            new { kind = "home", latitude = open.EndLatitude, longitude = open.EndLongitude }, ct);

        Assert.Equal(0, home!.Marked);
        Assert.True(work!.Marked >= 1);
        Assert.Equal(HttpStatusCode.BadRequest, secondHome.StatusCode);
        Assert.Equal("commutePlace.homeExists", await ProblemCodeAsync(secondHome, ct));
        Assert.Equal(new CommutePlaceDto(work.Place!.Id, CommutePlaceKind.Work, "Office", open.EndLatitude, open.EndLongitude, 300, false, null), work.Place);

        // A place notifies only once asked to, and a change that does not mention it keeps it.
        var notifying = await (await client.PutAsJsonAsync($"{placesUrl}/{work.Place.Id}",
            new { kind = "work", label = "Office", latitude = open.EndLatitude, longitude = open.EndLongitude, radiusMeters = 300, notify = true }, ct))
            .Content.ReadFromJsonAsync<CommutePlaceChange>(ct);
        var moved = await (await client.PutAsJsonAsync($"{placesUrl}/{work.Place.Id}",
            new { kind = "work", label = "Office", latitude = open.EndLatitude, longitude = open.EndLongitude, radiusMeters = 350 }, ct))
            .Content.ReadFromJsonAsync<CommutePlaceChange>(ct);
        Assert.True(notifying!.Place!.Notify);
        Assert.True(moved!.Place!.Notify);
        var labelled = await EntryAsync(open.Id);
        Assert.Equal(TripPurpose.Commute, labelled.Purpose);
        Assert.True(labelled.PurposeIsAutomatic);

        await client.DeleteAsync($"{placesUrl}/{home.Place!.Id}", ct);
        var removed = await (await client.DeleteAsync($"{placesUrl}/{work.Place.Id}", ct))
            .Content.ReadFromJsonAsync<CommutePlaceChange>(ct);

        Assert.Null(removed!.Place);
        Assert.Null((await EntryAsync(open.Id)).Purpose);
        Assert.Empty((await client.GetFromJsonAsync<List<CommutePlaceDto>>(placesUrl, ct))!);
    }

    // Through the whole stack, on the demo's trips: hiding needs a yes or no, hides the trip from
    // the map and keeps it in the log, the compact format serves the same trips, and a merge leaves
    // one trip where there were two.
    [Fact]
    public async Task Trips_CanBeHiddenAndShownAgain_AndJoinedWithTheNextOne()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var vin = (await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct))[0].GetProperty("vin").GetString();
        string Url(string path) => $"/api/vehicles/{vin}/trips{path}?from={DateTimeOffset.UtcNow.AddDays(-60):O}&to={DateTimeOffset.UtcNow:O}"
            .Replace("+", "%2B", StringComparison.Ordinal);
        var log = (await client.GetFromJsonAsync<List<TripLogEntry>>(Url("/log"), ct))!;
        var (first, second) = (log[0], log[1]);

        var unsaid = await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/{first.Id}/hidden", new { }, ct);
        var hidden = await (await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/{first.Id}/hidden", new { hidden = true }, ct))
            .Content.ReadFromJsonAsync<TripLogEntry>(ct);
        var mapWhileHidden = (await client.GetFromJsonAsync<List<JsonElement>>(Url(""), ct))!;
        var compactWhileHidden = (await client.GetFromJsonAsync<List<JsonElement>>($"{Url("")}&format=compact", ct))!;
        var unknownFormat = await client.GetAsync($"{Url("")}&format=gpx", ct);
        await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/{first.Id}/hidden", new { hidden = false }, ct);
        var merge = await client.PostAsync($"/api/vehicles/{vin}/trips/{first.Id}/merge-next", null, ct);
        var merged = await merge.Content.ReadFromJsonAsync<TripLogEntry>(ct);
        var logAfter = (await client.GetFromJsonAsync<List<TripLogEntry>>(Url("/log"), ct))!;

        Assert.Equal(HttpStatusCode.BadRequest, unsaid.StatusCode);
        Assert.Equal("trip.hiddenRequired", await ProblemCodeAsync(unsaid, ct));
        Assert.True(hidden!.IsHidden);
        // The trip being driven has no id yet.
        Assert.DoesNotContain(mapWhileHidden, t => t.GetProperty("id") is { ValueKind: JsonValueKind.Number } id && id.GetInt64() == first.Id);
        // The compact format is the same trips, the fixes packed.
        Assert.Equal(mapWhileHidden.Select(t => t.GetProperty("startedAt").GetDateTime()), compactWhileHidden.Select(t => t.GetProperty("startedAt").GetDateTime()));
        Assert.All(compactWhileHidden.Zip(mapWhileHidden), pair =>
        {
            var (compactTrip, plainTrip) = pair;
            var fixes = plainTrip.GetProperty("points").EnumerateArray().ToList();
            var line = PolylineCodec.Decode(compactTrip.GetProperty("line").GetString());
            var intervals = compactTrip.GetProperty("intervalsMs").EnumerateArray().Select(i => i.GetInt64()).ToList();
            var speeds = compactTrip.GetProperty("speeds").EnumerateArray().ToList();
            Assert.Equal(fixes.Count, line.Count);
            var at = compactTrip.GetProperty("startedAt").GetDateTime();
            for (var i = 0; i < fixes.Count; i++)
            {
                at = at.AddMilliseconds(intervals[i]);
                Assert.Equal(fixes[i].GetProperty("recordedAt").GetDateTime(), at, TimeSpan.FromMilliseconds(1));
                Assert.Equal(fixes[i].GetProperty("latitude").GetDouble(), line[i].Lat, 6);
                Assert.Equal(fixes[i].GetProperty("longitude").GetDouble(), line[i].Lng, 6);
                Assert.Equal(fixes[i].GetProperty("speed").ToString(), speeds[i].ToString());
            }
        });
        Assert.Equal(HttpStatusCode.BadRequest, unknownFormat.StatusCode);
        Assert.Equal("trip.unknownFormat", await ProblemCodeAsync(unknownFormat, ct));
        Assert.Equal(HttpStatusCode.OK, merge.StatusCode);
        Assert.Equal((first.StartedAt, second.EndedAt), (merged!.StartedAt, merged.EndedAt));
        Assert.Equal(log.Count - 1, logAfter.Count);
        Assert.DoesNotContain(logAfter, e => e.Id == second.Id);
    }

    // The demo car's favourite routes come with their runs; one is saved, changed and removed again,
    // and what does not fit is refused with its code.
    [Fact]
    public async Task FavouriteRoutes_AreListedWithTheirRuns_AndCanBeSavedChangedAndRemoved()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var vin = (await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct))[0].GetProperty("vin").GetString();
        var url = $"/api/vehicles/{vin}/favourite-routes";

        var seeded = (await client.GetFromJsonAsync<List<JsonElement>>(url, ct))!;
        var firstId = seeded[0].GetProperty("id").GetInt32();
        var runs = await client.GetFromJsonAsync<JsonElement>($"{url}/{firstId}/runs", ct);
        var unknownRuns = await client.GetAsync($"{url}/999999/runs", ct);

        var unnamed = await client.PostAsJsonAsync(url, new { name = " ", startLatitude = 52.0, startLongitude = 5.0, endLatitude = 52.1, endLongitude = 5.0 }, ct);
        var tooWide = await client.PostAsJsonAsync(url, new { name = "Wide", startLatitude = 52.0, startLongitude = 5.0, endLatitude = 52.1, endLongitude = 5.0, radiusMeters = 5000 }, ct);
        var offEarth = await client.PostAsJsonAsync(url, new { name = "Nowhere", startLatitude = 95.0, startLongitude = 5.0, endLatitude = 52.1, endLongitude = 5.0 }, ct);
        var created = await (await client.PostAsJsonAsync(url, new
        {
            name = "  Back roads  ",
            startLatitude = 52.0,
            startLongitude = 5.0,
            endLatitude = 52.1,
            endLongitude = 5.0,
            notify = true,
        }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var id = created.GetProperty("id").GetInt32();
        var changed = await (await client.PutAsJsonAsync($"{url}/{id}", new
        {
            name = "Back roads",
            startLatitude = 52.0,
            startLongitude = 5.0,
            endLatitude = 52.1,
            endLongitude = 5.0,
            radiusMeters = 500,
            bothWays = false,
        }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var removed = await client.DeleteAsync($"{url}/{id}", ct);
        var removedAgain = await client.DeleteAsync($"{url}/{id}", ct);
        var after = (await client.GetFromJsonAsync<List<JsonElement>>(url, ct))!;

        Assert.Equal(2, seeded.Count);
        Assert.All(seeded, route => Assert.True(route.GetProperty("summary").GetProperty("runs").GetInt32() >= 2));
        Assert.Equal(seeded[0].GetProperty("summary").GetProperty("runs").GetInt32(), runs.GetProperty("runs").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, unknownRuns.StatusCode);
        Assert.Equal("favouriteRoute.nameRequired", await ProblemCodeAsync(unnamed, ct));
        Assert.Equal("favouriteRoute.invalidRadius", await ProblemCodeAsync(tooWide, ct));
        Assert.Equal("favouriteRoute.invalidPosition", await ProblemCodeAsync(offEarth, ct));
        Assert.Equal("Back roads", created.GetProperty("name").GetString());
        Assert.Equal((250, true), (created.GetProperty("radiusMeters").GetInt32(), created.GetProperty("bothWays").GetBoolean()));
        Assert.Equal(0, created.GetProperty("summary").GetProperty("runs").GetInt32());
        Assert.Equal((500, false), (changed.GetProperty("radiusMeters").GetInt32(), changed.GetProperty("bothWays").GetBoolean()));
        // Asked for when saved, and kept by a change that leaves it out.
        Assert.True(created.GetProperty("notify").GetBoolean());
        Assert.True(changed.GetProperty("notify").GetBoolean());
        Assert.False(seeded[0].GetProperty("notify").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, removedAgain.StatusCode);
        Assert.Equal(seeded.Select(r => r.GetProperty("id").GetInt32()), after.Select(r => r.GetProperty("id").GetInt32()));
    }

    // A star is set and taken off through the API, and the log shows it; a request without a
    // value, or for a trip the car does not have, is refused.
    [Fact]
    public async Task Trips_CanBeStarredAndUnstarred()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var vin = (await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct))[0].GetProperty("vin").GetString();
        var logUrl = $"/api/vehicles/{vin}/trips/log?from={DateTimeOffset.UtcNow.AddDays(-60):O}&to={DateTimeOffset.UtcNow:O}"
            .Replace("+", "%2B", StringComparison.Ordinal);
        var trip = (await client.GetFromJsonAsync<List<TripLogEntry>>(logUrl, ct))!.First(e => !e.IsFavourite);

        var unsaid = await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/{trip.Id}/favourite", new { }, ct);
        var unknown = await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/999999/favourite", new { favourite = true }, ct);
        var starred = await (await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/{trip.Id}/favourite", new { favourite = true }, ct))
            .Content.ReadFromJsonAsync<TripLogEntry>(ct);
        var logWhileStarred = (await client.GetFromJsonAsync<List<TripLogEntry>>(logUrl, ct))!;
        var unstarred = await (await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/{trip.Id}/favourite", new { favourite = false }, ct))
            .Content.ReadFromJsonAsync<TripLogEntry>(ct);

        Assert.Equal(HttpStatusCode.BadRequest, unsaid.StatusCode);
        Assert.Equal("trip.favouriteRequired", await ProblemCodeAsync(unsaid, ct));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.True(starred!.IsFavourite);
        Assert.True(logWhileStarred.Single(e => e.Id == trip.Id).IsFavourite);
        Assert.False(unstarred!.IsFavourite);
    }

    // The statistics page asks for its period by local day, however long it is.
    [Fact]
    public async Task DailyStats_ServeEveryDayOfThePeriod_InTheBrowsersZone()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var vin = (await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct))[0].GetProperty("vin").GetString();

        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        var from = today.AddDays(-399);
        var stats = await client.GetFromJsonAsync<List<DailyStat>>(
            $"/api/vehicles/{vin}/stats/daily?from={from:yyyy-MM-dd}&to={today:yyyy-MM-dd}&timeZone=Europe/Amsterdam", ct);

        Assert.Equal(400, stats!.Count);
        Assert.Equal(from, stats[0].Date);
        // The demo car reports a month of history, so recent days carry figures.
        Assert.Contains(stats, s => s.EvSocPercent is not null);

        var unknownZone = await client.GetAsync($"/api/vehicles/{vin}/stats/daily?timeZone=Mars/Olympus_Mons", ct);
        Assert.Equal(HttpStatusCode.BadRequest, unknownZone.StatusCode);
        Assert.Contains("stats.timeZoneUnknown", await unknownZone.Content.ReadAsStringAsync(ct));

        // The raw history it replaces is gone.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/vehicles/{vin}/history", ct)).StatusCode);
    }

    // Through the whole stack, on the demo's trips: the editor answers for a saved trip, a route it
    // cannot take is refused with a problem code, a point the car never reported comes back placed
    // by hand in both formats, and a read-only token can read the editor but not save. The route is
    // reset at the end, since every host in this run shares the demo.
    [Fact]
    public async Task TripRoutes_CanBeEditedAndReset_ButNotWithAReadOnlyToken()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var trips = $"/api/vehicles/{DemoVin}/trips";
        var period = $"?from={DateTimeOffset.UtcNow.AddDays(-60):O}&to={DateTimeOffset.UtcNow:O}".Replace("+", "%2B", StringComparison.Ordinal);
        // Amsterdam to Almere: the demo has it leave 8 km from where the trip before it ended.
        var editor = (await client.GetFromJsonAsync<TripEditor>($"{trips}/5/editor", ct))!;
        var stop = editor.PreviousStop!;
        List<TripPointInput> route =
        [
            new(new DateTimeOffset(stop.SuggestedAt), stop.Latitude, stop.Longitude),
            .. editor.Points.Select(p => new TripPointInput(new DateTimeOffset(p.RecordedAt), p.Latitude, p.Longitude)),
        ];

        try
        {
            var unknown = await client.GetAsync($"{trips}/999/editor", ct);
            var tooShort = await client.PutAsJsonAsync($"{trips}/5/points", new TripPointsRequest(route[..1]), ct);
            var saved = await client.PutAsJsonAsync($"{trips}/5/points", new TripPointsRequest(route), ct);
            var after = await saved.Content.ReadFromJsonAsync<TripEditor>(ct);
            var compact = (await client.GetFromJsonAsync<List<JsonElement>>($"{trips}{period}&format=compact", ct))!;

            var created = await client.PostAsJsonAsync("/api/tokens", new { name = "Routes" }, ct);
            var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
            using var bearer = CreateClient(factory, handleCookies: false);
            bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            var read = await bearer.GetAsync($"{trips}/5/editor", ct);
            var write = await bearer.PutAsJsonAsync($"{trips}/5/points", new TripPointsRequest(route), ct);
            var reset = await bearer.PostAsync($"{trips}/5/points/reset", null, ct);

            Assert.True(editor.Suggestion);
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);
            Assert.Equal("trip.pointCount", await ProblemCodeAsync(tooShort, ct));
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            Assert.Equal(TripPointSource.Manual, after!.Points[0].Source);
            Assert.Equal(editor.Points, after.OriginalPoints);
            var sources = compact.Single(t => t.GetProperty("id") is { ValueKind: JsonValueKind.Number } id && id.GetInt64() == 5)
                .GetProperty("sources");
            Assert.Equal("manual", sources[0].GetString());
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
            Assert.Equal("token.readOnly", await ProblemCodeAsync(write, ct));
            Assert.Equal(HttpStatusCode.Forbidden, reset.StatusCode);
        }
        finally
        {
            var undone = await client.PostAsync($"{trips}/5/points/reset", null, ct);
            Assert.Null((await undone.Content.ReadFromJsonAsync<TripEditor>(ct))!.OriginalPoints);
        }
    }

    [Fact]
    public async Task PhoneGps_SaysWhenItStandsStill()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/dawarich/fusion", ct)).StatusCode);
        await PasswordLoginAsync(client, ct);

        var works = await client.GetFromJsonAsync<PhoneFusionStatusResponse>("/api/dawarich/fusion", ct);
        await client.PostAsJsonAsync("/api/demo/phone-gps", new { paused = true }, ct);
        var stands = await client.GetFromJsonAsync<PhoneFusionStatusResponse>("/api/dawarich/fusion", ct);
        await client.PostAsJsonAsync("/api/demo/phone-gps", new { paused = false }, ct);
        var worksAgain = await client.GetFromJsonAsync<PhoneFusionStatusResponse>("/api/dawarich/fusion", ct);

        Assert.Equal(new(null, 0), works);
        Assert.Equal("unreachable", stands!.Paused!.Reason);
        Assert.True(stands.Paused.Since < DateTime.UtcNow.AddDays(-1));
        Assert.True(stands.WaitingTrips > 0);
        Assert.Equal(new(null, 0), worksAgain);
    }

    [Fact]
    public async Task Dawarich_LinksAndBackfillRequireASessionAndAreDocumented()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var path = $"/api/vehicles/{DemoVin}/phone-trackers";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/dawarich/status", ct)).StatusCode);
        await PasswordLoginAsync(client, ct);
        var status = await client.GetFromJsonAsync<DawarichStatusResponse>("/api/dawarich/status", ct);
        Assert.Equal(new(true, "ok"), status);
        try
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(path, new { trackerIds = new[] { "" } }, ct)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(path, new { trackerIds = new[] { "demo-phone" } }, ct)).StatusCode);
            var trackers = (await client.GetFromJsonAsync<PhoneTrackersResponse>(path, ct))!;
            Assert.Single(trackers.Linked);
            Assert.Contains(trackers.Available, t => t.TrackerId == "demo-phone");
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{path}/backfill", new { from = DateTimeOffset.UtcNow.AddDays(1) }, ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync($"{path}/backfill", new { from = DateTimeOffset.UtcNow.AddDays(-30) }, ct)).StatusCode);
            var created = await client.PostAsJsonAsync("/api/tokens", new { name = "Phone read-only test" }, ct);
            var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
            using var bearer = CreateClient(factory, handleCookies: false);
            bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            Assert.Equal(HttpStatusCode.OK, (await bearer.GetAsync(path, ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await bearer.PutAsJsonAsync(path, new { trackerIds = Array.Empty<string>() }, ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await bearer.PostAsJsonAsync($"{path}/backfill", new { from = DateTimeOffset.UtcNow.AddDays(-30) }, ct)).StatusCode);
            var openApi = await client.GetFromJsonAsync<JsonElement>("/api/openapi/v1.json", ct);
            Assert.True(openApi.GetProperty("paths").TryGetProperty("/api/dawarich/status", out _));
            Assert.True(openApi.GetProperty("paths").TryGetProperty("/api/vehicles/{vin}/phone-trackers/backfill", out _));
        }
        finally
        {
            await client.PutAsJsonAsync(path, new { trackerIds = Array.Empty<string>() }, ct);
        }
    }

    // The installed app's positions: stored once however often a batch is sent, refused when
    // malformed, and only from a signed-in session, never a read-only token.
    [Fact]
    public async Task PhonePositions_AreStoredOnce_AndNeedASession()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var path = $"/api/vehicles/{DemoVin}/phone-positions";
        var now = DateTimeOffset.UtcNow;
        var batch = new
        {
            trackerId = "fake-device-0001",
            positions = new[]
            {
                new { recordedAt = now.AddMinutes(-2), latitude = 52.0, longitude = 5.0, accuracyM = 5.0, speedKmh = 40.0 },
                new { recordedAt = now.AddMinutes(-1), latitude = 52.005, longitude = 5.0, accuracyM = 5.0, speedKmh = 40.0 },
            },
        };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(path, batch, ct)).StatusCode);
        await PasswordLoginAsync(client, ct);

        var first = await client.PostAsJsonAsync(path, batch, ct);
        Assert.Equal(new(2), await first.Content.ReadFromJsonAsync<PhonePositionsStored>(ct));
        var again = await client.PostAsJsonAsync(path, batch, ct);
        Assert.Equal(new(0), await again.Content.ReadFromJsonAsync<PhonePositionsStored>(ct));

        var badTracker = await client.PostAsJsonAsync(path, batch with { trackerId = "x" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, badTracker.StatusCode);
        Assert.Equal("phone.invalidTracker", (await badTracker.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString());
        var badPosition = await client.PostAsJsonAsync(path, new
        {
            batch.trackerId,
            positions = new[] { new { recordedAt = now, latitude = 95.0, longitude = 5.0, accuracyM = 5.0, speedKmh = 40.0 } },
        }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, badPosition.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync("/api/vehicles/FAKEVN00000000009/phone-positions", batch, ct)).StatusCode);

        var created = await client.PostAsJsonAsync("/api/tokens", new { name = "Phone positions read-only test" }, ct);
        var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
        using var bearer = CreateClient(factory, handleCookies: false);
        bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.Forbidden, (await bearer.PostAsJsonAsync(path, batch, ct)).StatusCode);
    }
}
