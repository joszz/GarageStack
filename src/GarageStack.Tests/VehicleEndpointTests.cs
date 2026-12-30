using System.Net;
using System.Text.Json;
using GarageStack.Api.Endpoints;
using GarageStack.Core.Models;
using GarageStack.Data.Demo;
using Microsoft.Extensions.DependencyInjection;

namespace GarageStack.Tests;

/// <summary>
/// The car's other endpoints end to end: charge sessions, maintenance, tyres, notifications,
/// the widget and the RDW lookup.
/// </summary>
public sealed class VehicleEndpointTests : ApiHostTests
{
    // The demo runs no Worker, so it seeds the weekly summary the Worker would have sent, from
    // the same demo data the statistics show.
    [Fact]
    public async Task Demo_HoldsTheWeeklySummaryTheWorkerWouldHaveSent()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var notifications = await client.GetFromJsonAsync<JsonElement>("/api/notifications", ct);
        var summary = notifications.EnumerateArray().Single(n => n.GetProperty("category").GetString() == "weekly-summary");

        Assert.StartsWith("Your week: ", summary.GetProperty("title").GetString());
        Assert.Contains(" kWh", summary.GetProperty("body").GetString());
    }

    // The list leaves the curves out; one session's curve is asked for by its start, and is in kW.
    [Fact]
    public async Task ChargeSessions_ListThePeriod_AndGiveOneSessionsPowerCurve()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var url = $"/api/vehicles/{DemoVin}/charge-sessions";

        var sessions = await client.GetFromJsonAsync<JsonElement>(url, ct);
        var first = sessions.EnumerateArray().First(s => s.GetProperty("endedAt").ValueKind != JsonValueKind.Null);
        Assert.False(first.TryGetProperty("powerPoints", out _));

        string At(string property) => Uri.EscapeDataString(first.GetProperty(property).GetString()!);
        var curve = await client.GetFromJsonAsync<JsonElement>($"{url}/power?from={At("startedAt")}&to={At("endedAt")}", ct);
        Assert.NotEmpty(curve.EnumerateArray());
        Assert.All(curve.EnumerateArray(), point => Assert.InRange(point.GetProperty("powerKw").GetDouble(), 0.5, 100));

        var noStart = await client.GetAsync($"{url}/power", ct);
        Assert.Equal("range.fromRequired", await ProblemCodeAsync(noStart, ct));
    }

    // An item's whole life: added, listed, a service logged against it, removed with its log.
    [Fact]
    public async Task MaintenanceItem_CanBeAddedLoggedAndRemoved()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var items = $"/api/vehicles/{DemoVin}/maintenance";
        var name = $"Brake fluid {Guid.NewGuid():N}";

        var created = await client.PostAsJsonAsync(items, new { name, intervalMonths = 24 }, ct);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetInt32();
        var logged = await client.PostAsJsonAsync(
            $"{items}/{id}/log", new { performedAt = DateTime.UtcNow.AddDays(-1), odometerKm = 1200, notes = "replaced" }, ct);
        var log = await client.GetFromJsonAsync<JsonElement>($"{items}/{id}/log", ct);
        var deleted = await client.DeleteAsync($"{items}/{id}", ct);
        var after = await client.GetFromJsonAsync<JsonElement>(items, ct);

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, logged.StatusCode);
        Assert.Equal("replaced", Assert.Single(log.EnumerateArray()).GetProperty("notes").GetString());
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.DoesNotContain(after.EnumerateArray(), item => item.GetProperty("name").GetString() == name);
    }

    [Fact]
    public async Task Weather_IsAWeekOfDaysInTheZoneAskedFor()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var url = $"/api/vehicles/{DemoVin}/weather";

        var days = await client.GetFromJsonAsync<JsonElement>($"{url}?timeZone=Europe/Amsterdam", ct);
        var unknown = await client.GetAsync($"{url}?timeZone=Nowhere/Land", ct);

        Assert.InRange(days.GetArrayLength(), 6, 7);
        Assert.True(days[1].GetProperty("minTemperatureC").GetDouble() < days[1].GetProperty("maxTemperatureC").GetDouble());
        Assert.Equal("stats.timeZoneUnknown", await ProblemCodeAsync(unknown, ct));
    }

    // Due by distance: around when follows from how much the demo car is driven.
    [Fact]
    public async Task MaintenanceItem_DueByDistanceHasAnExpectedDate()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var items = await client.GetFromJsonAsync<JsonElement>($"/api/vehicles/{DemoVin}/maintenance", ct);

        var rotation = items.EnumerateArray().Single(i => i.GetProperty("name").GetString() == "Tyre rotation");
        var expected = DateOnly.Parse(rotation.GetProperty("expectedDueDate").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(expected > DateOnly.FromDateTime(DateTime.UtcNow));
        var untracked = items.EnumerateArray().Single(i => i.GetProperty("name").GetString() == "Cabin air filter");
        Assert.Equal(JsonValueKind.Null, untracked.GetProperty("expectedDueDate").ValueKind);
    }

    [Theory]
    [InlineData("""{"name":"","intervalKm":10000}""", "maintenance.nameRequired")]
    [InlineData("""{"name":"Oil"}""", "maintenance.intervalRequired")]
    [InlineData("""{"name":"Oil","intervalMonths":121}""", "maintenance.intervalMonthsOutOfRange")]
    public async Task MaintenanceItem_IsRefusedWithTheRuleItBreaks(string body, string code)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var response = await client.PostAsync(
            $"/api/vehicles/{DemoVin}/maintenance",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
            ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, await ProblemCodeAsync(response, ct));
    }

    [Fact]
    public async Task Notifications_ListAndRefuseAnUnknownOne()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var list = await client.GetAsync("/api/notifications", ct);
        var archive = await client.PatchAsync("/api/notifications/987654/archive", null, ct);
        var delete = await client.DeleteAsync("/api/notifications/987654", ct);

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(JsonValueKind.Array, (await list.Content.ReadFromJsonAsync<JsonElement>(ct)).ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, archive.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    // Unsubscribing an endpoint the server never had is not an error: the browser may be cleaning up.
    [Fact]
    public async Task PushUnsubscribe_OfAnUnknownEndpoint_Succeeds()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var response = await client.PostAsJsonAsync("/api/push/unsubscribe", new { endpoint = "https://push.example/unknown" }, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The widget has no session: its key is the whole of its protection.
    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("wrong-key", HttpStatusCode.Unauthorized)]
    [InlineData("widget-test-key", HttpStatusCode.OK)]
    public async Task Widget_AnswersOnlyTheConfiguredKey(string? key, HttpStatusCode expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory(s => s["Widget__ApiKey"] = "widget-test-key");
        using var client = CreateClient(factory);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/widget/{DemoVin}/status");
        if (key is not null) request.Headers.Add("X-Widget-Key", key);

        var response = await client.SendAsync(request, ct);

        Assert.Equal(expected, response.StatusCode);
    }

    // The demo's rear right tyre loses air over its last twelve days, which the trend picks out.
    [Fact]
    public async Task TyreHistory_HasAMonthOfDays_AndTheTrendFindsTheLeakingTyre()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        using var history = System.Text.Json.JsonDocument.Parse(
            await client.GetStringAsync($"/api/vehicles/{DemoVin}/tyres?timeZone=Europe/Amsterdam", ct));

        Assert.Equal(30, history.RootElement.GetProperty("days").GetArrayLength());
        var trend = history.RootElement.GetProperty("trend");
        Assert.True(trend.GetProperty("rearRight").GetDouble() <= -0.15);
        Assert.True(trend.GetProperty("frontLeft").GetDouble() > -0.15);
        Assert.Equal(14, history.RootElement.GetProperty("trendDays").GetInt32());
        Assert.Equal(["rearRight"], history.RootElement.GetProperty("losing").EnumerateArray().Select(p => p.GetString()));
        Assert.False(trend.TryGetProperty("own", out _));
    }

    // Two days of half hours up to the reading on the dashboard, for a demo car that never sleeps.
    [Fact]
    public async Task Temperatures_AreTwoDaysOfHalfHours_UpToNow()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var points = await client.GetFromJsonAsync<TemperaturePoint[]>($"/api/vehicles/{DemoVin}/temperatures", ct);

        Assert.InRange(points!.Length, 96, 97);
        Assert.All(points, p => Assert.NotNull(p.InteriorTemperature));
        Assert.All(points.Zip(points.Skip(1)), pair => Assert.Equal(TimeSpan.FromMinutes(30), pair.Second.At - pair.First.At));
        Assert.InRange(points[^1].ExteriorTemperature!.Value, 13, 15);

        var inverted = await client.GetAsync($"/api/vehicles/{DemoVin}/temperatures?from=2026-01-02T00:00:00Z&to=2026-01-01T00:00:00Z", ct);
        Assert.Equal(HttpStatusCode.BadRequest, inverted.StatusCode);
        Assert.Equal("range.inverted", await ProblemCodeAsync(inverted, ct));
    }

    [Fact]
    public async Task Widget_WithoutAConfiguredKey_SaysItIsSwitchedOff()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/widget/{DemoVin}/status");
        request.Headers.Add("X-Widget-Key", "anything");

        var response = await client.SendAsync(request, ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("widget.notConfigured", await ProblemCodeAsync(response, ct));
    }

    // The demo answers for the RDW itself: a plate goes in as typed, comes back as the RDW keys it,
    // and is looked up straight away. A read-only token reads it but cannot change it. The demo
    // car's plate is put back at the end, since every host in this run shares it.
    [Fact]
    public async Task Rdw_PlateIsNormalizedAndLookedUpAtOnce_AndTokensOnlyRead()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var rdwUrl = $"/api/vehicles/{DemoVin}/rdw";
        var plateUrl = $"/api/vehicles/{DemoVin}/license-plate";

        var seeded = await client.GetFromJsonAsync<RdwStatusDto>(rdwUrl, ct);
        try
        {
            var changed = await client.PutAsJsonAsync(plateUrl, new { licensePlate = " ab-12-cd " }, ct);
            var status = await changed.Content.ReadFromJsonAsync<RdwStatusDto>(ct);
            var invalid = await client.PutAsJsonAsync(plateUrl, new { licensePlate = "AB.12" }, ct);
            var cleared = await (await client.PutAsJsonAsync(plateUrl, new { licensePlate = "" }, ct))
                .Content.ReadFromJsonAsync<RdwStatusDto>(ct);

            Assert.Equal("ZZ123Z", seeded!.LicensePlate);
            Assert.Equal(DemoRdwClient.ApkDaysLeft, seeded.Info!.ApkDaysLeft);
            Assert.Single(seeded.Info.Recalls, r => r.Open);

            Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
            Assert.Equal("AB12CD", status!.LicensePlate);
            Assert.True(status.Info!.Found);
            Assert.NotNull(status.Info.FetchedAt);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.Equal("rdw.invalidPlate", await ProblemCodeAsync(invalid, ct));
            Assert.Equal(new RdwStatusDto(null, null), cleared);

            var created = await client.PostAsJsonAsync("/api/tokens", new { name = "RDW" }, ct);
            var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
            using var bearer = CreateClient(factory, handleCookies: false);
            bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            var read = await bearer.GetAsync(rdwUrl, ct);
            var write = await bearer.PutAsJsonAsync(plateUrl, new { licensePlate = "AB12CD" }, ct);

            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
            Assert.Equal("token.readOnly", await ProblemCodeAsync(write, ct));
        }
        finally
        {
            await client.PutAsJsonAsync(plateUrl, new { licensePlate = "ZZ123Z" }, ct);
        }
    }

    // Switched off, the API says so in a way the browser recognises, and asks the RDW nothing.
    [Fact]
    public async Task Rdw_SwitchedOff_AnswersDisabled()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory(s => s["RDW_ENABLED"] = "false");
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var read = await client.GetAsync($"/api/vehicles/{DemoVin}/rdw", ct);
        var write = await client.PutAsJsonAsync($"/api/vehicles/{DemoVin}/license-plate", new { licensePlate = "AB12CD" }, ct);

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(RdwEndpoints.DisabledCode, await ProblemCodeAsync(read, ct));
        Assert.Equal(HttpStatusCode.NotFound, write.StatusCode);
        Assert.Equal(RdwEndpoints.DisabledCode, await ProblemCodeAsync(write, ct));
    }
}
