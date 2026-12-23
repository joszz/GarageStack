using System.Net;
using System.Text.Json;

namespace GarageStack.Tests;

/// <summary>
/// A live trip link of the demo car, which is on the road: made while signed in, read without a
/// session by its token in a header, over once the car parks, and refused when stopped or unknown.
/// </summary>
public sealed class LiveTripEndpointTests : ApiHostTests
{
    private const string Links = $"/api/vehicles/{DemoVin}/live-links";
    private const string Live = "/api/live";

    private static async Task<JsonElement> ReadLiveAsync(HttpClient anonymous, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Live);
        request.Headers.Add("X-Live-Token", token);
        var response = await anonymous.SendAsync(request, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    [Fact]
    public async Task ALink_ShowsTheDrive_WithoutSigningIn_AndEndsWhenTheCarParks()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        using var anonymous = CreateClient(factory, handleCookies: false);
        await PasswordLoginAsync(client, ct);

        var made = await client.PostAsJsonAsync(Links, new { hours = 2 }, ct);
        Assert.Equal(HttpStatusCode.OK, made.StatusCode);
        var body = await made.Content.ReadFromJsonAsync<JsonElement>(ct);
        var token = body.GetProperty("token").GetString()!;
        Assert.Equal("driving", body.GetProperty("link").GetProperty("state").GetString());

        var listed = await client.GetFromJsonAsync<JsonElement>(Links, ct);
        Assert.Equal(1, listed.GetArrayLength());
        Assert.False(listed[0].TryGetProperty("token", out _));

        var live = await ReadLiveAsync(anonymous, token, ct);
        Assert.Equal("driving", live.GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Number, live.GetProperty("position").GetProperty("latitude").ValueKind);

        var parked = await client.PostAsJsonAsync($"/api/demo/status/{DemoVin}", new { driving = false }, ct);
        Assert.Equal(HttpStatusCode.NoContent, parked.StatusCode);

        var ended = await ReadLiveAsync(anonymous, token, ct);
        Assert.Equal("ended", ended.GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, ended.GetProperty("position").ValueKind);
        Assert.Equal(0, ended.GetProperty("trail").GetArrayLength());
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>(Links, ct)).GetArrayLength());
    }

    [Fact]
    public async Task AStoppedLink_ShowsNothing_AndAnUnknownOneIsRefused()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        using var anonymous = CreateClient(factory, handleCookies: false);
        await PasswordLoginAsync(client, ct);

        var body = await (await client.PostAsJsonAsync(Links, new { hours = 1 }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var id = body.GetProperty("link").GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{Links}/{id}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{Links}/999999", ct)).StatusCode);

        var stopped = await ReadLiveAsync(anonymous, body.GetProperty("token").GetString()!, ct);
        Assert.Equal("ended", stopped.GetProperty("state").GetString());

        using var unknown = new HttpRequestMessage(HttpMethod.Get, Live);
        unknown.Headers.Add("X-Live-Token", "not-a-token");
        Assert.Equal("live.unknown", await ProblemCodeAsync(await anonymous.SendAsync(unknown, ct), ct));
        Assert.Equal("live.unknown", await ProblemCodeAsync(await anonymous.GetAsync(Live, ct), ct));
    }

    [Fact]
    public async Task MakingOne_NeedsASession_SensibleHours_AndRoomForIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        using var anonymous = CreateClient(factory, handleCookies: false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(Links, new { hours = 1 }, ct)).StatusCode);
        await PasswordLoginAsync(client, ct);
        Assert.Equal("live.hoursInvalid", await ProblemCodeAsync(await client.PostAsJsonAsync(Links, new { hours = 0 }, ct), ct));
        Assert.Equal("live.hoursInvalid", await ProblemCodeAsync(await client.PostAsJsonAsync(Links, new { hours = 13 }, ct), ct));

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Links, new { hours = 1 }, ct)).StatusCode);
        Assert.Equal("live.tooMany", await ProblemCodeAsync(await client.PostAsJsonAsync(Links, new { hours = 1 }, ct), ct));
    }
}
