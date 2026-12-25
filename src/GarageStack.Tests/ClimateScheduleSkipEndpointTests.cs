using System.Net;
using System.Text.Json;

namespace GarageStack.Tests;

/// <summary>Skipping a climate schedule's next run through the API, and undoing it.</summary>
public sealed class ClimateScheduleSkipEndpointTests : ApiHostTests
{
    private const string Schedules = $"/api/vehicles/{DemoVin}/climate-schedules";

    // At the time of day furthest from now, so no run comes due during a test.
    private static object Request(int temperatureC = 21, string? startTime = null) => new
    {
        enabled = true,
        startTime = startTime ?? DateTime.UtcNow.AddHours(12).ToString("HH:mm"),
        days = new[] { 1, 2, 3, 4, 5, 6, 7 },
        timeZoneId = "UTC",
        mode = "on",
        temperatureC,
    };

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private static DateTime? Time(JsonElement schedule, string name) =>
        schedule.GetProperty(name) is { ValueKind: JsonValueKind.String } value ? value.GetDateTime() : null;

    [Fact]
    public async Task ASkippedRun_IsLeftOut_UntilItIsUndone()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var created = await ReadAsync(await client.PostAsJsonAsync(Schedules, Request(), ct), ct);
        var skip = $"{Schedules}/{created.GetProperty("id").GetInt32()}/skip";
        var run = Time(created, "nextRunUtc")!.Value;

        var skipped = await ReadAsync(await client.PostAsJsonAsync(skip, new { runUtc = run }, ct), ct);
        var again = await ReadAsync(await client.PostAsJsonAsync(skip, new { runUtc = run }, ct), ct);
        var undone = await ReadAsync(await client.DeleteAsync(skip, ct), ct);

        Assert.True(skipped.GetProperty("enabled").GetBoolean());
        Assert.Equal(run, Time(skipped, "skippedRunUtc"));
        Assert.Equal(run.AddDays(1), Time(skipped, "nextRunUtc"));
        Assert.Equal(run.AddDays(1), Time(again, "nextRunUtc"));
        Assert.Null(Time(undone, "skippedRunUtc"));
        Assert.Equal(run, Time(undone, "nextRunUtc"));
    }

    [Fact]
    public async Task AnotherRunThanTheNext_IsRefused_AndAnUnknownScheduleIsNotFound()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var created = await ReadAsync(await client.PostAsJsonAsync(Schedules, Request(), ct), ct);
        var yesterday = new { runUtc = Time(created, "nextRunUtc")!.Value.AddDays(-1) };

        var late = await client.PostAsJsonAsync($"{Schedules}/{created.GetProperty("id").GetInt32()}/skip", yesterday, ct);
        var unknown = await client.PostAsJsonAsync($"{Schedules}/999999/skip", yesterday, ct);
        var unknownUndo = await client.DeleteAsync($"{Schedules}/999999/skip", ct);

        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Equal("climateSchedule.runGone", await ProblemCodeAsync(late, ct));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownUndo.StatusCode);
    }

    [Fact]
    public async Task AnEdit_KeepsTheSkip_UnlessItMovesTheRun()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var startTime = DateTime.UtcNow.AddHours(12).ToString("HH:mm");
        var created = await ReadAsync(await client.PostAsJsonAsync(Schedules, Request(startTime: startTime), ct), ct);
        var url = $"{Schedules}/{created.GetProperty("id").GetInt32()}";
        var run = Time(created, "nextRunUtc")!.Value;
        await ReadAsync(await client.PostAsJsonAsync($"{url}/skip", new { runUtc = run }, ct), ct);

        var warmer = await ReadAsync(await client.PutAsJsonAsync(url, Request(23, startTime), ct), ct);
        var moved = await ReadAsync(await client.PutAsJsonAsync(url, Request(23, DateTime.UtcNow.AddHours(11).ToString("HH:mm")), ct), ct);

        Assert.Equal(run, Time(warmer, "skippedRunUtc"));
        Assert.Equal(run.AddDays(1), Time(warmer, "nextRunUtc"));
        Assert.Null(Time(moved, "skippedRunUtc"));
        Assert.True(Time(moved, "nextRunUtc") < run);
    }
}
