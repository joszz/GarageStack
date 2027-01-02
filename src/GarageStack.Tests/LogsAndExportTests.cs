using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace GarageStack.Tests;

/// <summary>
/// The log viewer, the data export and the diagnostics zip, and who may read them.
/// </summary>
public sealed class LogsAndExportTests : ApiHostTests
{
    [Fact]
    public async Task Logs_InDemoMode_ShowTheDemoWorkersEntries_WhenNoWorkerDirectoryIsSet()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var page = await client.GetFromJsonAsync<JsonElement>("/api/logs?source=worker&limit=5", ct);

        Assert.Equal(5, page.GetProperty("entries").GetArrayLength());
        Assert.Contains(page.GetProperty("sources").EnumerateArray(),
            s => s.GetProperty("name").GetString() == "worker" && s.GetProperty("available").GetBoolean());
    }

    [Fact]
    public async Task Logs_ShowTheWorkersEntries_FromItsDirectory_FilteredByLevel()
    {
        var ct = TestContext.Current.CancellationToken;
        var workerLogs = Directory.CreateTempSubdirectory("garagestack-worker-logs-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(workerLogs, "worker-20261016.log"),
                "2026-10-16 10:00:00.000 +02:00 [INF] Worker heartbeat started\n" +
                "2026-10-16 10:05:00.000 +02:00 [WRN] MQTT broker connection failed\n", ct);
            await using var factory = CreatePasswordOnlyFactory(s => s["LogFiles__WorkerDirectory"] = workerLogs);
            using var client = CreateClient(factory);
            await PasswordLoginAsync(client, ct);

            var page = await client.GetFromJsonAsync<JsonElement>("/api/logs?source=worker&level=Warning", ct);

            var entry = Assert.Single(page.GetProperty("entries").EnumerateArray());
            Assert.Equal("MQTT broker connection failed", entry.GetProperty("message").GetString());
            Assert.Equal("Warning", entry.GetProperty("level").GetString());
            Assert.Equal("worker", entry.GetProperty("source").GetString());
            Assert.Contains(page.GetProperty("sources").EnumerateArray(),
                s => s.GetProperty("name").GetString() == "worker" && s.GetProperty("available").GetBoolean());
        }
        finally
        {
            Directory.Delete(workerLogs, recursive: true);
        }
    }

    [Fact]
    public async Task Logs_UnknownSource_IsRefused()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var response = await client.GetAsync("/api/logs?source=gateway", ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("logs.sourceUnknown", await ProblemCodeAsync(response, ct));
    }

    // The viewer scrolls back a page at a time with each page's older cursor, and live mode asks
    // with the newer one for what was written since.
    [Fact]
    public async Task Logs_PageBackWithTheOlderCursor_AndReadOnWithTheNewerOne()
    {
        var ct = TestContext.Current.CancellationToken;
        var workerLogs = Directory.CreateTempSubdirectory("garagestack-worker-logs-").FullName;
        var file = Path.Combine(workerLogs, "worker-20261016.log");
        try
        {
            await File.WriteAllTextAsync(file,
                "2026-10-16 10:00:00.000 +02:00 [INF] first\n" +
                "2026-10-16 10:01:00.000 +02:00 [INF] second\n", ct);
            await using var factory = CreatePasswordOnlyFactory(s => s["LogFiles__WorkerDirectory"] = workerLogs);
            using var client = CreateClient(factory);
            await PasswordLoginAsync(client, ct);

            var newest = await client.GetFromJsonAsync<JsonElement>("/api/logs?source=worker&limit=1", ct);
            var older = await client.GetFromJsonAsync<JsonElement>(
                $"/api/logs?source=worker&limit=1&before={Uri.EscapeDataString(newest.GetProperty("older").GetString()!)}", ct);
            await File.AppendAllTextAsync(file, "2026-10-16 10:02:00.000 +02:00 [INF] third\n", ct);
            var live = await client.GetFromJsonAsync<JsonElement>(
                $"/api/logs?source=worker&limit=1&after={Uri.EscapeDataString(newest.GetProperty("newer").GetString()!)}", ct);

            Assert.True(newest.GetProperty("reset").GetBoolean());
            Assert.Equal("second", Assert.Single(newest.GetProperty("entries").EnumerateArray()).GetProperty("message").GetString());
            var first = Assert.Single(older.GetProperty("entries").EnumerateArray());
            Assert.Equal("first", first.GetProperty("message").GetString());
            Assert.Equal("worker-20261016.log:0", first.GetProperty("id").GetString());
            Assert.Equal(JsonValueKind.Null, older.GetProperty("older").ValueKind);
            Assert.False(live.GetProperty("reset").GetBoolean());
            Assert.Equal("third", Assert.Single(live.GetProperty("entries").EnumerateArray()).GetProperty("message").GetString());
        }
        finally
        {
            Directory.Delete(workerLogs, recursive: true);
        }
    }

    [Theory]
    [InlineData("before=..%2Fapi-20261016.log%3A0")]
    [InlineData("before=api-20261016.log%3A0&after=api-20261016.log%3A0")]
    public async Task Logs_ACursorThatNoPageGave_IsRefused(string query)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var response = await client.GetAsync($"/api/logs?{query}", ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("logs.cursorInvalid", await ProblemCodeAsync(response, ct));
    }

    [Fact]
    public async Task Export_IsAZipOfEverything_WithTheTelemetryAsCsv()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var response = await client.GetAsync("/api/export", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        await using var body = await response.Content.ReadAsStreamAsync(ct);
        using var zip = new System.IO.Compression.ZipArchive(body);
        var names = zip.Entries.Select(e => e.FullName).ToHashSet();
        var folder = $"vehicles/{DemoVin}";
        Assert.Contains("export.json", names);
        Assert.Contains("notifications.json", names);
        // The demo's webhook, without what would let a reader of the export post to it.
        using (var webhooks = JsonDocument.Parse(zip.GetEntry("webhooks.json")!.Open()))
        {
            var webhook = webhooks.RootElement[0];
            Assert.False(webhook.TryGetProperty("secret", out _));
            Assert.Equal("/", new Uri(webhook.GetProperty("address").GetString()!).AbsolutePath);
        }
        foreach (var file in new[] { "vehicle.json", "trips.json", "maintenance.json", "reminders.json", "climate-schedules.json", "commute-places.json", "telemetry.csv", "phone-trackers.json", "phone-positions.json", "favourite-routes.json" })
            Assert.Contains($"{folder}/{file}", names);

        using var csv = new StreamReader(zip.GetEntry($"{folder}/telemetry.csv")!.Open());
        var header = (await csv.ReadLineAsync(ct))!.Split(',');
        Assert.Contains("RecordedAt", header);
        Assert.Contains("TyrePressureRearRight", header);
        Assert.NotNull(await csv.ReadLineAsync(ct));

        using var trips = System.Text.Json.JsonDocument.Parse(zip.GetEntry($"{folder}/trips.json")!.Open());
        Assert.True(trips.RootElement.GetArrayLength() > 0);
        var id = trips.RootElement[0].GetProperty("id").GetInt64();
        using var route = JsonDocument.Parse(zip.GetEntry($"{folder}/routes/{id}.json")!.Open());
        Assert.True(route.RootElement.GetProperty("points").GetArrayLength() > 0);
    }

    [Fact]
    public async Task Export_NeedsASignedInSession()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);

        var response = await client.GetAsync("/api/export", ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // Made to be attached to a public issue: the demo car's VIN and plate appear nowhere in it,
    // and its readings come without the columns that say where it was.
    [Fact]
    public async Task Diagnostics_IsAnAnonymizedZip()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var response = await client.GetAsync("/api/diagnostics", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("garagestack-diagnostics-", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        await using var body = await response.Content.ReadAsStreamAsync(ct);
        using var zip = new System.IO.Compression.ZipArchive(body);
        Assert.Equal(
            ["cars/car-1/car.json", "cars/car-1/telemetry.csv", "diagnostics.json", "logs.txt"],
            zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));

        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            var text = await reader.ReadToEndAsync(ct);
            Assert.DoesNotContain(DemoVin, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("***" + DemoVin[^4..], text, StringComparison.Ordinal);
            Assert.DoesNotContain("ZZ123Z", text, StringComparison.OrdinalIgnoreCase);
        }

        using var csv = new StreamReader(zip.GetEntry("cars/car-1/telemetry.csv")!.Open());
        var header = (await csv.ReadLineAsync(ct))!.Split(',');
        Assert.Contains("RecordedAt", header);
        Assert.Contains("MileageOfTheDay", header);
        Assert.DoesNotContain("Latitude", header);
        Assert.DoesNotContain("Longitude", header);
        Assert.NotNull(await csv.ReadLineAsync(ct));

        using var car = JsonDocument.Parse(zip.GetEntry("cars/car-1/car.json")!.Open());
        Assert.Equal("bev", car.RootElement.GetProperty("vehicleType").GetString());
        Assert.False(car.RootElement.TryGetProperty("vin", out _));
        Assert.False(car.RootElement.TryGetProperty("licensePlate", out _));

        using var diagnostics = JsonDocument.Parse(zip.GetEntry("diagnostics.json")!.Open());
        Assert.True(diagnostics.RootElement.GetProperty("demoMode").GetBoolean());
        Assert.Equal("Healthy", diagnostics.RootElement.GetProperty("health").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Diagnostics_NeedsASignedInSession()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);

        var response = await client.GetAsync("/api/diagnostics", ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
