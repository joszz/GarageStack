using System.Net;
using System.Text.Json;

namespace GarageStack.Tests;

/// <summary>
/// Climate schedules that start before the car usually leaves a place, on the demo host: its
/// home has a weekday routine (DemoDepartureSource), its other places none.
/// </summary>
public sealed class ClimateScheduleDepartureTests : ApiHostTests
{
    private const string Schedules = $"/api/vehicles/{DemoVin}/climate-schedules";
    private const string Places = $"/api/vehicles/{DemoVin}/commute-places";

    private static object Request(int? lead, int? placeId) => new
    {
        name = "Leaving home",
        enabled = true,
        startTime = "07:30",
        days = new[] { 1, 2, 3, 4, 5 },
        timeZoneId = "Europe/Amsterdam",
        mode = "on",
        temperatureC = 21,
        rearDefroster = false,
        seatLeftLevel = 0,
        seatRightLevel = 0,
        onlyBelowC = (double?)null,
        onlyAboveC = (double?)null,
        durationMinutes = 10,
        departureLeadMinutes = lead,
        placeId,
    };

    private static async Task<(int Home, int Other)> PlacesAsync(HttpClient client, CancellationToken ct)
    {
        var places = await client.GetFromJsonAsync<JsonElement>(Places, ct);
        var home = places.EnumerateArray().First(p => p.GetProperty("kind").GetString() == "home");
        var other = places.EnumerateArray().First(p => p.GetProperty("kind").GetString() != "home");
        return (home.GetProperty("id").GetInt32(), other.GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task TheUsualDepartures_AreTheWeekdaysTheCarLeavesHome()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var (home, other) = await PlacesAsync(client, ct);

        var fromHome = await client.GetFromJsonAsync<JsonElement>($"{Places}/{home}/departures?timeZoneId=Europe/Amsterdam", ct);
        var fromElsewhere = await client.GetFromJsonAsync<JsonElement>($"{Places}/{other}/departures?timeZoneId=Europe/Amsterdam", ct);
        var badZone = await client.GetAsync($"{Places}/{home}/departures?timeZoneId=Mars/Olympus", ct);
        var unknown = await client.GetAsync($"{Places}/999999/departures?timeZoneId=Europe/Amsterdam", ct);

        var days = fromHome.GetProperty("days").EnumerateArray().ToList();
        Assert.Equal([1, 2, 3, 4, 5], days.Select(d => d.GetProperty("day").GetInt32()));
        Assert.All(days, d => Assert.StartsWith("07:", d.GetProperty("time").GetString()));
        Assert.Empty(fromElsewhere.GetProperty("days").EnumerateArray());
        Assert.Equal(HttpStatusCode.BadRequest, badZone.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task ASchedule_BeforeTheUsualDeparture_RunsALeadBeforeIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var (home, other) = await PlacesAsync(client, ct);

        var created = await client.PostAsJsonAsync(Schedules, Request(15, home), ct);
        var noRoutine = await client.PostAsJsonAsync(Schedules, Request(15, other), ct);

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var schedule = await created.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(15, schedule.GetProperty("departureLeadMinutes").GetInt32());
        Assert.Equal(home, schedule.GetProperty("placeId").GetInt32());
        var next = TimeZoneInfo.ConvertTimeFromUtc(
            schedule.GetProperty("nextRunUtc").GetDateTime().ToUniversalTime(),
            TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam"));
        // The demo leaves home from 07:35 to 07:55, so a quarter of an hour before is from 07:20.
        Assert.InRange(next.TimeOfDay, new TimeSpan(7, 20, 0), new TimeSpan(7, 40, 0));
        Assert.InRange((int)next.DayOfWeek, 1, 5);

        Assert.Equal(HttpStatusCode.OK, noRoutine.StatusCode);
        var waiting = await noRoutine.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(JsonValueKind.Null, waiting.GetProperty("nextRunUtc").ValueKind);
    }

    [Fact]
    public async Task RemovingThePlace_SwitchesItsSchedulesOff()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var (_, other) = await PlacesAsync(client, ct);
        var created = await (await client.PostAsJsonAsync(Schedules, Request(15, other), ct))
            .Content.ReadFromJsonAsync<JsonElement>(ct);

        (await client.DeleteAsync($"{Places}/{other}", ct)).EnsureSuccessStatusCode();

        var schedules = await client.GetFromJsonAsync<JsonElement>(Schedules, ct);
        var schedule = schedules.EnumerateArray().Single(s => s.GetProperty("id").GetInt32() == created.GetProperty("id").GetInt32());
        Assert.False(schedule.GetProperty("enabled").GetBoolean());
        Assert.Equal(JsonValueKind.Null, schedule.GetProperty("departureLeadMinutes").ValueKind);
        Assert.Equal(JsonValueKind.Null, schedule.GetProperty("placeId").ValueKind);
        // Saved again as it is, it is a schedule at a set time.
        var saved = await client.PutAsJsonAsync($"{Schedules}/{created.GetProperty("id").GetInt32()}", Request(null, null), ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
    }

    [Fact]
    public async Task TheFrostDefrost_NeedsTheCarParkedAtAPlaceWithARoutine()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        // The demo car is out driving, not parked at home.
        var response = await client.PostAsync($"{Schedules}/defrost-before-departure", null, ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("climateSchedule.noDeparture", await ProblemCodeAsync(response, ct));
    }

    [Theory]
    [InlineData(15, null, "climateSchedule.departureIncomplete")]
    [InlineData(7, 0, "climateSchedule.leadInvalid")]
    [InlineData(15, 999999, "climateSchedule.placeUnknown")]
    public async Task AnIncompleteOrWrongDeparture_IsRefused(int lead, int? place, string code)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var (home, _) = await PlacesAsync(client, ct);

        var response = await client.PostAsJsonAsync(Schedules, Request(lead, place == 0 ? home : place), ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, await ProblemCodeAsync(response, ct));
    }
}
