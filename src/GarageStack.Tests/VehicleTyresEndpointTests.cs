using System.Net;
using System.Text.Json;

namespace GarageStack.Tests;

/// <summary>
/// The tyres on the demo car: summer tyres, until the reminder's button says winter tyres were
/// fitted, which logs the swap under the maintenance item chosen for it.
/// </summary>
public sealed class VehicleTyresEndpointTests : ApiHostTests
{
    private const string Tyres = $"/api/vehicles/{DemoVin}/tyre-set";
    private const string Maintenance = $"/api/vehicles/{DemoVin}/maintenance";

    [Fact]
    public async Task TheSetOnTheCar_IsSetAndFitted_AndTheSwapLogged()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var demo = await client.GetFromJsonAsync<JsonElement>(Tyres, ct);
        Assert.Equal("summer", demo.GetProperty("fitted").GetString());

        var items = await client.GetFromJsonAsync<JsonElement>(Maintenance, ct);
        var rotation = items.EnumerateArray().Single(i => i.GetProperty("name").GetString() == "Tyre rotation");
        var itemId = rotation.GetProperty("id").GetInt32();
        var logBefore = (await client.GetFromJsonAsync<JsonElement>($"{Maintenance}/{itemId}/log", ct)).GetArrayLength();

        var saved = await client.PutAsJsonAsync(Tyres, new { fitted = "summer", logItemId = itemId }, ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var fitted = await client.PostAsJsonAsync($"{Tyres}/fitted", new { fitted = "winter" }, ct);
        var body = await fitted.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("winter", body.GetProperty("fitted").GetString());
        Assert.Equal(JsonValueKind.String, body.GetProperty("fittedAt").ValueKind);
        var logAfter = (await client.GetFromJsonAsync<JsonElement>($"{Maintenance}/{itemId}/log", ct)).GetArrayLength();
        Assert.Equal(logBefore + 1, logAfter);
    }

    [Fact]
    public async Task ASetThatIsNone_OrAnotherCarsItem_IsRefused()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var badSet = await client.PutAsJsonAsync(Tyres, new { fitted = "spiked", logItemId = (int?)null }, ct);
        var allSeasonFitted = await client.PostAsJsonAsync($"{Tyres}/fitted", new { fitted = "all-season" }, ct);
        var unknownItem = await client.PutAsJsonAsync(Tyres, new { fitted = "winter", logItemId = 999999 }, ct);

        Assert.Equal("tyres.fittedInvalid", await ProblemCodeAsync(badSet, ct));
        Assert.Equal("tyres.fittedInvalid", await ProblemCodeAsync(allSeasonFitted, ct));
        Assert.Equal("tyres.logItemUnknown", await ProblemCodeAsync(unknownItem, ct));
    }
}
