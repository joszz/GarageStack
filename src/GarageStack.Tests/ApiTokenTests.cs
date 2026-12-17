using System.Net;
using System.Text.Json;

namespace GarageStack.Tests;

/// <summary>
/// Read-only API tokens and the calendar link: what they may read, what they may not, and
/// that they stop working once revoked or replaced.
/// </summary>
public sealed class ApiTokenTests : ApiHostTests
{
    // A token made in a session reads as that account, and only reads: no commands, no changes,
    // no more tokens. Revoked, it stops working at once.
    [Fact]
    public async Task ApiToken_ReadsAsItsAccount_OnlyReads_AndStopsWhenRevoked()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);

        var created = await session.PostAsJsonAsync("/api/tokens", new { name = "Watch" }, ct);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>(ct);
        var token = body.GetProperty("token").GetString()!;
        var id = body.GetProperty("details").GetProperty("id").GetInt32();
        Assert.StartsWith("gs_", token);

        using var bearer = CreateClient(factory, handleCookies: false);
        bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var vehicles = await bearer.GetAsync("/api/vehicles", ct);
        var settings = await bearer.GetAsync("/api/settings", ct);
        var command = await bearer.PostAsJsonAsync($"/api/vehicles/{DemoVin}/commands/lock", new { value = "True" }, ct);
        var tokens = await bearer.GetAsync("/api/tokens", ct);

        Assert.Equal(HttpStatusCode.OK, vehicles.StatusCode);
        Assert.Equal(HttpStatusCode.OK, settings.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, command.StatusCode);
        Assert.Equal("token.readOnly", await ProblemCodeAsync(command, ct));
        Assert.Equal("token.cannotManageTokens", await ProblemCodeAsync(tokens, ct));

        // The list shows what the token starts with, never the token.
        var listed = await session.GetStringAsync("/api/tokens", ct);
        Assert.Contains(token[..9], listed);
        Assert.DoesNotContain(token, listed);

        var revoked = await session.DeleteAsync($"/api/tokens/{id}", ct);
        var afterRevoke = await bearer.GetAsync("/api/vehicles", ct);

        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterRevoke.StatusCode);
    }

    [Fact]
    public async Task ApiToken_Unknown_IsUnauthorized()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var bearer = CreateClient(factory, handleCookies: false);
        bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "gs_not-a-real-token");

        var response = await bearer.GetAsync("/api/vehicles", ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // The calendar link opens the feed and nothing else: a calendar app keeps its address, and
    // syncs it to its own servers.
    [Fact]
    public async Task CalendarLink_OpensTheFeedOnly_AndStopsWhenReplacedOrStopped()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        using var anonymous = CreateClient(factory, handleCookies: false);

        var before = await session.GetFromJsonAsync<JsonElement>("/api/calendar/link", ct);
        Assert.False(before.GetProperty("exists").GetBoolean());

        var created = await session.PostAsync("/api/calendar/link", null, ct);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;

        var feed = await anonymous.GetAsync($"/api/calendar/feed.ics?token={token}&culture=nl", ct);
        Assert.Equal(HttpStatusCode.OK, feed.StatusCode);
        Assert.Equal("text/calendar", feed.Content.Headers.ContentType?.MediaType);
        Assert.True(feed.Headers.CacheControl?.NoStore);
        var ics = await feed.Content.ReadAsStringAsync(ct);
        Assert.StartsWith("BEGIN:VCALENDAR", ics);
        // The demo has climate schedules, so the coming runs are there, in Dutch.
        Assert.Contains("SUMMARY:Klimaat aan", ics);

        var status = await session.GetFromJsonAsync<JsonElement>("/api/calendar/link", ct);
        Assert.True(status.GetProperty("exists").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, status.GetProperty("lastUsedAt").ValueKind);

        // Not a key to the API, and not listed with the API tokens.
        using var bearer = CreateClient(factory, handleCookies: false);
        bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.GetAsync("/api/vehicles", ct)).StatusCode);
        Assert.DoesNotContain("Calendar feed", await session.GetStringAsync("/api/tokens", ct));

        // A new link replaces the old one.
        var replaced = await session.PostAsync("/api/calendar/link", null, ct);
        var newToken = (await replaced.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
        var old = await anonymous.GetAsync($"/api/calendar/feed.ics?token={token}", ct);
        Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
        Assert.Equal("calendar.unknownLink", await ProblemCodeAsync(old, ct));

        var stopped = await session.DeleteAsync("/api/calendar/link", ct);
        Assert.Equal(HttpStatusCode.NoContent, stopped.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/calendar/feed.ics?token={newToken}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await session.DeleteAsync("/api/calendar/link", ct)).StatusCode);
    }

    [Fact]
    public async Task CalendarFeed_RefusesAReadTokenOrNone_AndAReadTokenCannotManageTheLink()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        using var anonymous = CreateClient(factory, handleCookies: false);

        var created = await session.PostAsJsonAsync("/api/tokens", new { name = "Script" }, ct);
        var readToken = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/calendar/feed.ics", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/calendar/feed.ics?token={readToken}", ct)).StatusCode);

        using var bearer = CreateClient(factory, handleCookies: false);
        bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", readToken);
        var link = await bearer.GetAsync("/api/calendar/link", ct);
        Assert.Equal(HttpStatusCode.Forbidden, link.StatusCode);
        Assert.Equal("token.cannotManageTokens", await ProblemCodeAsync(link, ct));
    }

    // The export is every trip and every position, the logs and the diagnostics the services' own:
    // a token meant for a dashboard sensor must not carry those off. The same session reads them.
    [Theory]
    [InlineData("/api/export")]
    [InlineData("/api/logs")]
    [InlineData("/api/diagnostics")]
    public async Task ApiToken_CannotReadTheExportTheLogsOrTheDiagnostics(string path)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        var created = await session.PostAsJsonAsync("/api/tokens", new { name = "Sensor" }, ct);
        var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
        using var bearer = CreateClient(factory, handleCookies: false);
        bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var withToken = await bearer.GetAsync(path, ct);
        var withSession = await session.GetAsync(path, ct);

        Assert.Equal(HttpStatusCode.Forbidden, withToken.StatusCode);
        Assert.Equal("token.sessionOnly", await ProblemCodeAsync(withToken, ct));
        Assert.Equal(HttpStatusCode.OK, withSession.StatusCode);
    }

    // A forward-auth proxy in front (oauth2-proxy and the like) can pass its own bearer token on.
    // That is not a GarageStack token, so the session cookie next to it still decides.
    [Fact]
    public async Task AForeignBearerHeader_LeavesTheSessionSignedIn()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        session.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "eyJhbGciOiJSUzI1NiJ9.e30.c2ln");

        var response = await session.GetAsync("/api/vehicles", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("", "token.nameRequired")]
    [InlineData("   ", "token.nameRequired")]
    public async Task ApiToken_WithoutAName_IsRefused(string name, string code)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);

        var response = await session.PostAsJsonAsync("/api/tokens", new { name }, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, await ProblemCodeAsync(response, ct));
    }
}
