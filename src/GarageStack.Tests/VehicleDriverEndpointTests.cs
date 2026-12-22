using System.Net;
using System.Text.Json;

namespace GarageStack.Tests;

/// <summary>
/// The drivers of the demo car, Sam and Robin: Sam's phone went along on two trips, Robin's on the
/// second of them too, so the demo trip log shows who drove one and asks about the other.
/// </summary>
public sealed class VehicleDriverEndpointTests : ApiHostTests
{
    private const string Drivers = $"/api/vehicles/{DemoVin}/drivers";
    private const string Trips = $"/api/vehicles/{DemoVin}/trips";

    private static async Task<List<JsonElement>> PhoneTripsAsync(HttpClient client, CancellationToken ct)
    {
        var log = await client.GetFromJsonAsync<JsonElement>(
            $"{Trips}/log?from={DateTimeOffset.UtcNow.AddDays(-60):O}&to={DateTimeOffset.UtcNow:O}".Replace("+", "%2B", StringComparison.Ordinal), ct);
        return [.. log.EnumerateArray().Where(e => e.GetProperty("onBoardDriverIds").GetArrayLength() > 0)];
    }

    private static async Task<(int Sam, int Robin)> DemoDriversAsync(HttpClient client, CancellationToken ct)
    {
        var list = await client.GetFromJsonAsync<JsonElement>(Drivers, ct);
        var drivers = list.GetProperty("drivers").EnumerateArray().ToList();
        int Id(string name) => drivers.Single(d => d.GetProperty("name").GetString() == name).GetProperty("id").GetInt32();
        return (Id("Sam"), Id("Robin"));
    }

    [Fact]
    public async Task TheDemoTrips_ShowWhoDrove_AndAskWhenTwoPhonesWentAlong()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var (sam, robin) = await DemoDriversAsync(client, ct);

        var list = await client.GetFromJsonAsync<JsonElement>(Drivers, ct);
        var phones = list.GetProperty("phones").EnumerateArray().Select(p => p.GetProperty("trackerId").GetString()).ToList();
        Assert.Contains("demo-phone", phones);
        Assert.Contains("app:demo-passenger", phones);

        var trips = await PhoneTripsAsync(client, ct);
        Assert.Equal(2, trips.Count);
        var alone = trips.Single(t => t.GetProperty("onBoardDriverIds").GetArrayLength() == 1);
        var shared = trips.Single(t => t.GetProperty("onBoardDriverIds").GetArrayLength() == 2);
        Assert.Equal(sam, alone.GetProperty("driverId").GetInt32());
        Assert.True(alone.GetProperty("driverIsAutomatic").GetBoolean());
        Assert.Equal(JsonValueKind.Null, shared.GetProperty("driverId").ValueKind);

        // Picking who drove the shared trip, and someone who is no driver of this car.
        var sharedId = shared.GetProperty("id").GetInt64();
        var picked = await client.PutAsJsonAsync($"{Trips}/{sharedId}/driver", new { driverId = robin }, ct);
        var unknown = await client.PutAsJsonAsync($"{Trips}/{sharedId}/driver", new { driverId = 999999 }, ct);
        var missing = await client.PutAsJsonAsync($"{Trips}/999999/driver", new { driverId = robin }, ct);

        var entry = await picked.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(robin, entry.GetProperty("driverId").GetInt32());
        Assert.False(entry.GetProperty("driverIsAutomatic").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal("trip.driverUnknown", await ProblemCodeAsync(unknown, ct));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        // Removing Robin leaves Sam the only one on board: the phones say Sam drove.
        var removed = await client.DeleteAsync($"{Drivers}/{robin}", ct);
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.True((await removed.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("relabelled").GetInt32() >= 1);
        Assert.All(await PhoneTripsAsync(client, ct), t => Assert.Equal(sam, t.GetProperty("driverId").GetInt32()));
    }

    [Fact]
    public async Task ADriver_IsNamedOnce_AndAPhoneBelongsToOneDriver()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var (sam, _) = await DemoDriversAsync(client, ct);

        async Task<string?> RefusedAsync(HttpResponseMessage response)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return await ProblemCodeAsync(response, ct);
        }

        Assert.Equal("driver.nameRequired", await RefusedAsync(await client.PostAsJsonAsync(Drivers, new { name = " " }, ct)));
        Assert.Equal("driver.nameTooLong", await RefusedAsync(await client.PostAsJsonAsync(Drivers, new { name = new string('x', 41) }, ct)));
        Assert.Equal("driver.nameTaken", await RefusedAsync(await client.PostAsJsonAsync(Drivers, new { name = "sam" }, ct)));
        Assert.Equal("driver.phoneTaken", await RefusedAsync(
            await client.PostAsJsonAsync(Drivers, new { name = "Alex", trackerIds = new[] { "demo-phone" } }, ct)));
        Assert.Equal("driver.phoneInvalid", await RefusedAsync(
            await client.PostAsJsonAsync(Drivers, new { name = "Alex", trackerIds = new[] { " fake-phone" } }, ct)));

        var added = await client.PostAsJsonAsync(Drivers, new { name = " Alex ", trackerIds = new[] { "fake-phone" } }, ct);
        var driver = (await added.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("driver");
        Assert.Equal("Alex", driver.GetProperty("name").GetString());

        // Sam keeps a name and phone of their own on an edit, and takes no one else's.
        var renamed = await client.PutAsJsonAsync($"{Drivers}/{sam}", new { name = "Sam", trackerIds = new[] { "demo-phone", "app:fake-tablet" } }, ct);
        var takes = await client.PutAsJsonAsync($"{Drivers}/{sam}", new { name = "Sam", trackerIds = new[] { "fake-phone" } }, ct);
        var gone = await client.PutAsJsonAsync($"{Drivers}/999999", new { name = "Nobody" }, ct);
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal("driver.phoneTaken", await RefusedAsync(takes));
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }
}
