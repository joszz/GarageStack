using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GarageStack.Api.Mcp;
using Microsoft.AspNetCore.Mvc.Testing;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace GarageStack.Tests;

/// <summary>
/// The MCP server, end to end over HTTP against the demo data: the tools a token sees, how a
/// mistake comes back, and who may not connect.
/// </summary>
public sealed class McpServerFlowTests : ApiHostTests
{
    private const string McpInitialize =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""";

    [Fact]
    public async Task Mcp_WithAToken_ListsTheReadOnlyTools_AndAnswersAboutTheDemoCar()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        var token = await CreateTokenAsync(factory, ct);

        await using var client = await ConnectMcpAsync(factory, token, ct);
        var tools = await client.ListToolsAsync(cancellationToken: ct);

        Assert.Equal(McpToolsTests.ExpectedTools.Order(), tools.Select(t => t.Name).Order());
        Assert.All(tools, t => Assert.True(t.ProtocolTool.Annotations?.ReadOnlyHint, $"{t.Name} is not marked read-only"));

        var status = await client.CallToolAsync("get_vehicle_status", new Dictionary<string, object?> { ["vin"] = DemoVin }, cancellationToken: ct);
        var summary = await client.CallToolAsync("get_period_summary", new Dictionary<string, object?> { ["vin"] = DemoVin }, cancellationToken: ct);
        var trips = await client.CallToolAsync("get_trips", new Dictionary<string, object?> { ["vin"] = DemoVin, ["timeZone"] = "Europe/Amsterdam" }, cancellationToken: ct);

        Assert.NotEqual(true, status.IsError);
        using var statusJson = JsonDocument.Parse(TextOf(status));
        Assert.Equal(DemoVin, statusJson.RootElement.GetProperty("vin").GetString());
        Assert.True(statusJson.RootElement.TryGetProperty("position", out _));

        Assert.NotEqual(true, summary.IsError);
        using var summaryJson = JsonDocument.Parse(TextOf(summary));
        Assert.True(summaryJson.RootElement.GetProperty("trips").GetInt32() > 0);

        Assert.NotEqual(true, trips.IsError);
        using var tripsJson = JsonDocument.Parse(TextOf(trips));
        var first = tripsJson.RootElement.GetProperty("trips")[0];
        Assert.True(first.GetProperty("start").TryGetProperty("latitude", out _));

        // The route of a trip the list named.
        var route = await client.CallToolAsync("get_trip_route",
            new Dictionary<string, object?> { ["vin"] = DemoVin, ["tripId"] = first.GetProperty("id").GetInt64() }, cancellationToken: ct);
        Assert.NotEqual(true, route.IsError);
        using var routeJson = JsonDocument.Parse(TextOf(route));
        Assert.True(routeJson.RootElement.GetProperty("points").GetArrayLength() > 0);
    }

    [Fact]
    public async Task Mcp_TellsTheDemoCarsPlaces_TheVisitsToOne_AndItsClimateSchedules()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        var token = await CreateTokenAsync(factory, ct);
        await using var client = await ConnectMcpAsync(factory, token, ct);

        var places = await client.CallToolAsync("get_visited_places", new Dictionary<string, object?> { ["vin"] = DemoVin }, cancellationToken: ct);
        using var placesJson = JsonDocument.Parse(TextOf(places));
        var home = placesJson.RootElement.GetProperty("places").EnumerateArray()
            .Single(p => p.TryGetProperty("kind", out var kind) && kind.GetString() == "home");
        var visits = await client.CallToolAsync("get_place_visits",
            new Dictionary<string, object?> { ["vin"] = DemoVin, ["tripId"] = home.GetProperty("latestTripId").GetInt64() }, cancellationToken: ct);
        using var visitsJson = JsonDocument.Parse(TextOf(visits));
        Assert.Equal(home.GetProperty("visits").GetInt32(), visitsJson.RootElement.GetProperty("visitCount").GetInt32());

        var schedules = await client.CallToolAsync("get_climate_schedules", new Dictionary<string, object?> { ["vin"] = DemoVin }, cancellationToken: ct);
        using var schedulesJson = JsonDocument.Parse(TextOf(schedules));
        var work = schedulesJson.RootElement.GetProperty("schedules").EnumerateArray()
            .Single(s => s.TryGetProperty("name", out var name) && name.GetString() == "Work");
        Assert.Equal("home", work.GetProperty("departureFrom").GetString());
    }

    // get_trips lists hidden trips when asked, so their route has to be there as well. Shown again
    // at the end, since every host in this run shares the demo trips.
    [Fact]
    public async Task Mcp_AHiddenTrip_StillHasItsRoute()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        var token = await CreateTokenAsync(factory, ct);
        await using var client = await ConnectMcpAsync(factory, token, ct);
        var trips = await client.CallToolAsync("get_trips", new Dictionary<string, object?> { ["vin"] = DemoVin }, cancellationToken: ct);
        using var tripsJson = JsonDocument.Parse(TextOf(trips));
        var id = tripsJson.RootElement.GetProperty("trips")[3].GetProperty("id").GetInt64();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        var hiddenUrl = $"/api/vehicles/{DemoVin}/trips/{id}/hidden";

        (await session.PutAsJsonAsync(hiddenUrl, new { hidden = true }, ct)).EnsureSuccessStatusCode();
        try
        {
            var route = await client.CallToolAsync("get_trip_route",
                new Dictionary<string, object?> { ["vin"] = DemoVin, ["tripId"] = id }, cancellationToken: ct);

            using var routeJson = JsonDocument.Parse(TextOf(route));
            Assert.True(routeJson.RootElement.GetProperty("points").GetArrayLength() > 0);
        }
        finally
        {
            await session.PutAsJsonAsync(hiddenUrl, new { hidden = false }, ct);
        }
    }

    [Fact]
    public async Task Mcp_AMistake_ComesBackAsAToolError_ThatSaysWhatToSend()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        var token = await CreateTokenAsync(factory, ct);
        await using var client = await ConnectMcpAsync(factory, token, ct);

        var result = await client.CallToolAsync("get_vehicle_status",
            new Dictionary<string, object?> { ["vin"] = "FAKEVN00000000001" }, cancellationToken: ct);

        Assert.True(result.IsError);
        Assert.Contains("list_vehicles", TextOf(result));
    }

    [Fact]
    public async Task Mcp_WithoutAToken_IsUnauthorized_EvenWithASession()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();

        using var anonymous = CreateClient(factory, handleCookies: false);
        var withoutToken = await anonymous.SendAsync(McpRequest(), ct);

        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        var withSession = await session.SendAsync(McpRequest(), ct);

        using var unknown = CreateClient(factory, handleCookies: false);
        unknown.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "gs_not-a-real-token");
        var withUnknownToken = await unknown.SendAsync(McpRequest(), ct);

        Assert.Equal(HttpStatusCode.Unauthorized, withoutToken.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, withSession.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, withUnknownToken.StatusCode);
    }

    [Fact]
    public async Task Mcp_ARevokedToken_StopsWorking()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        var created = await session.PostAsJsonAsync("/api/tokens", new { name = "Assistant" }, ct);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>(ct);
        var token = body.GetProperty("token").GetString()!;

        using var bearer = CreateClient(factory, handleCookies: false);
        bearer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var before = await bearer.SendAsync(McpRequest(), ct);
        await session.DeleteAsync($"/api/tokens/{body.GetProperty("details").GetProperty("id").GetInt32()}", ct);
        var after = await bearer.SendAsync(McpRequest(), ct);

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    private static HttpRequestMessage McpRequest()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, McpSetup.Path)
        {
            Content = new StringContent(McpInitialize, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        return request;
    }

    private static async Task<string> CreateTokenAsync(WebApplicationFactory<GarageStack.Api.ApiEntryPoint> factory, CancellationToken ct)
    {
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        var created = await session.PostAsJsonAsync("/api/tokens", new { name = "Assistant" }, ct);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>(ct);
        return body.GetProperty("token").GetString()!;
    }

    private static async Task<McpClient> ConnectMcpAsync(
        WebApplicationFactory<GarageStack.Api.ApiEntryPoint> factory, string token, CancellationToken ct)
    {
        var http = CreateClient(factory, handleCookies: false);
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, McpSetup.Path),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" },
            },
            http,
            ownsHttpClient: true);
        return await McpClient.CreateAsync(transport, cancellationToken: ct);
    }

    private static string TextOf(CallToolResult result) =>
        string.Concat(result.Content.OfType<TextContentBlock>().Select(c => c.Text));
}
