using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using GarageStack.Core.Models;
using GarageStack.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GarageStack.Tests;

/// <summary>
/// API tokens that send commands: what they may send, that they never open the car and touch
/// nothing else, that they end, and that the deployment decides whether they exist at all.
/// </summary>
public sealed class CommandTokenTests : ApiHostTests
{
    private const string CommandsUrl = $"/api/vehicles/{DemoVin}/commands";

    private static async Task<HttpResponseMessage> CreateAsync(HttpClient session, object request, CancellationToken ct) =>
        await session.PostAsJsonAsync("/api/tokens", request, ct);

    private static async Task<HttpClient> BearerAsync(TestApiFactory factory, HttpClient session, object request, CancellationToken ct)
    {
        var created = await CreateAsync(session, request, ct);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
        var bearer = CreateClient(factory, handleCookies: false);
        bearer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return bearer;
    }

    private static readonly object CommandToken = new { name = "Button", scope = "commands", expiresInDays = 30 };

    [Fact]
    public async Task CommandToken_ReadsAndSendsCommands_ButNeverOpensTheCar()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        using var bearer = await BearerAsync(factory, session, CommandToken, ct);

        Assert.Equal(HttpStatusCode.OK, (await bearer.GetAsync("/api/vehicles", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bearer.PostAsJsonAsync($"{CommandsUrl}/lock", new { value = "True" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bearer.PostAsJsonAsync($"{CommandsUrl}/climate", new { value = "off" }, ct)).StatusCode);

        foreach (var (command, value) in new[] { ("lock", "False"), ("boot", "false"), ("power-tailgate", "open") })
        {
            var refused = await bearer.PostAsJsonAsync($"{CommandsUrl}/{command}", new { value }, ct);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal("token.cannotOpen", await ProblemCodeAsync(refused, ct));
        }

        // The same command from the session that made the token does go out.
        Assert.Equal(HttpStatusCode.OK, (await session.PostAsJsonAsync($"{CommandsUrl}/lock", new { value = "False" }, ct)).StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/tokens", "token.cannotManageTokens")]
    [InlineData("POST", "/api/tokens", "token.commandsOnly")]
    [InlineData("PUT", $"/api/vehicles/{DemoVin}/power-tailgate", "token.commandsOnly")]
    [InlineData("GET", "/api/export", "token.sessionOnly")]
    [InlineData("GET", "/api/logs", "token.sessionOnly")]
    [InlineData("GET", "/api/webhooks", "token.sessionOnly")]
    [InlineData("POST", "/api/webhooks", "token.commandsOnly")]
    public async Task CommandToken_TouchesNothingElse(string method, string path, string code)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        using var bearer = await BearerAsync(factory, session, CommandToken, ct);

        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method != "GET") request.Content = JsonContent.Create(new { enabled = true, name = "More" });
        var refused = await bearer.SendAsync(request, ct);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(code, await ProblemCodeAsync(refused, ct));
    }

    // Tokens made before scopes for commands existed, and those made without asking for one.
    [Fact]
    public async Task ReadToken_SendsNoCommand()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        using var bearer = await BearerAsync(factory, session, new { name = "Watch" }, ct);

        var refused = await bearer.PostAsJsonAsync($"{CommandsUrl}/lock", new { value = "True" }, ct);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("token.readOnly", await ProblemCodeAsync(refused, ct));
    }

    [Theory]
    [InlineData("commands", null, "token.expiryRequired")]
    [InlineData("commands", 0, "token.expiryInvalid")]
    [InlineData("commands", 366, "token.expiryInvalid")]
    [InlineData("admin", 30, "token.scopeInvalid")]
    public async Task Create_WithoutAnEndOrWithAnUnknownScope_IsRefused(string scope, int? expiresInDays, string code)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);

        var refused = await CreateAsync(session, new { name = "Button", scope, expiresInDays }, ct);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(code, await ProblemCodeAsync(refused, ct));
    }

    [Fact]
    public async Task CommandToken_Expired_OpensNothing_AndTheListSaysWhenItEnded()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        using var bearer = await BearerAsync(factory, session, CommandToken, ct);

        var yesterday = DateTime.UtcNow.AddDays(-1);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var token = await db.ApiTokens.OrderByDescending(t => t.Id).FirstAsync(t => t.Scope == ApiTokenScope.Commands, ct);
            token.ExpiresAt = yesterday;
            await db.SaveChangesAsync(ct);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.GetAsync("/api/vehicles", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.PostAsJsonAsync($"{CommandsUrl}/lock", new { value = "True" }, ct)).StatusCode);
        var listed = await session.GetFromJsonAsync<JsonElement>("/api/tokens", ct);
        Assert.Contains(listed.EnumerateArray(), t =>
            t.GetProperty("scope").GetString() == "commands" && t.GetProperty("expiresAt").GetDateTime().ToUniversalTime() < DateTime.UtcNow);
    }

    // Off is the default outside demo mode. A token made while it was on keeps reading.
    [Fact]
    public async Task SwitchedOff_NoTokenIsMadeForCommands_AndOneThatIsThereSendsNone()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory(settings => settings["API_TOKEN_COMMANDS_ENABLED"] = "false");
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);

        var refused = await CreateAsync(session, CommandToken, ct);
        using var bearer = await BearerAsync(factory, session, new { name = "Earlier" }, ct);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var token = await db.ApiTokens.OrderByDescending(t => t.Id).FirstAsync(t => t.Name == "Earlier", ct);
            token.Scope = ApiTokenScope.Commands;
            await db.SaveChangesAsync(ct);
        }
        var command = await bearer.PostAsJsonAsync($"{CommandsUrl}/lock", new { value = "True" }, ct);

        Assert.Equal("token.commandsOff", await ProblemCodeAsync(refused, ct));
        Assert.False((await session.GetFromJsonAsync<JsonElement>("/api/tokens/options", ct)).GetProperty("commandsEnabled").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, command.StatusCode);
        Assert.Equal("token.commandsOff", await ProblemCodeAsync(command, ct));
        Assert.Equal(HttpStatusCode.OK, (await bearer.GetAsync("/api/vehicles", ct)).StatusCode);
    }

    // A script in a loop is stopped after ten a minute; someone at the buttons is not.
    [Fact]
    public async Task CommandToken_HasATighterRateLimitThanASession()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        using var bearer = await BearerAsync(factory, session, CommandToken, ct);

        async Task<HttpStatusCode> LockAsync(HttpClient client) =>
            (await client.PostAsJsonAsync($"{CommandsUrl}/lock", new { value = "True" }, ct)).StatusCode;

        // One more than two windows hold, in case a new minute starts halfway.
        var byToken = new List<HttpStatusCode>();
        for (var i = 0; i < 21; i++) byToken.Add(await LockAsync(bearer));
        var bySession = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++) bySession.Add(await LockAsync(session));

        Assert.Contains(HttpStatusCode.TooManyRequests, byToken);
        Assert.DoesNotContain(HttpStatusCode.TooManyRequests, bySession);
    }
}
