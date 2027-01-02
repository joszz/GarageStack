using System.Net;
using GarageStack.Api.Endpoints;
using GarageStack.Api.Services;
using Microsoft.AspNetCore.Mvc.Testing;

namespace GarageStack.Tests;

/// <summary>
/// What the pipeline does with any request: readiness, the coded problems it refuses with,
/// the origin and cookie checks, and rate limiting.
/// </summary>
public sealed class RequestHandlingTests : ApiHostTests
{
    // An uptime monitor has no session: readiness answers without one, and in demo mode it checks
    // the in-memory database only, since there is no broker and no Worker.
    [Fact]
    public async Task Readiness_AnswersWithoutSignIn_NamingEachCheck()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);

        var response = await client.GetAsync(HealthEndpoints.ReadinessPath, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            """{"status":"healthy","checks":{"database":"healthy"}}""",
            await response.Content.ReadAsStringAsync(ct));
    }

    [Fact]
    public async Task UpdateNotice_NeedsASignedInUser()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var anonymous = CreateClient(factory);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/updates", ct)).StatusCode);

        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // The test host never asks GitHub, so there is nothing to offer.
        var update = await client.GetFromJsonAsync<UpdateInfo>("/api/updates", ct);
        Assert.Equal(UpdateInfo.None, update);

        // Asked for by hand it still does not, and says that the check is off.
        var check = await client.PostAsync("/api/updates/check", null, ct);
        var overview = await check.Content.ReadFromJsonAsync<UpdateOverview>(ct);
        Assert.Equal(UpdateStatus.Off, overview!.Status);
        Assert.Empty(overview.Releases);
    }

    [Fact]
    public async Task ForeignOrigin_IsRefusedWithACodedProblem()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        request.Headers.Add("Origin", "https://evil.example.com");

        var response = await client.SendAsync(request, ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.Equal("csrf.originNotAllowed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(403, problem.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task InvalidRequest_IsRefusedWithACodedProblem()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);

        var response = await client.PostAsJsonAsync("/api/map/reverse", new { points = Array.Empty<object>() }, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.Equal("map.pointsRequired", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("points must contain at least one coordinate", problem.RootElement.GetProperty("detail").GetString());

        // An empty entry in the list is the caller's mistake too, on both calls that take points.
        foreach (var path in new[] { "/api/map/reverse", "/api/map/match" })
        {
            var emptyPoint = await client.PostAsJsonAsync(path, new { points = new object?[] { null, null } }, ct);
            Assert.Equal(HttpStatusCode.BadRequest, emptyPoint.StatusCode);
        }
    }

    // The Docker default: the session cookie is Secure exactly when the browser came in over HTTPS,
    // so a TLS proxy gets the flag and a plain-HTTP LAN install can still sign in.
    [Theory]
    [InlineData("https://localhost", true)]
    [InlineData("http://localhost", false)]
    public async Task AutoCookieSecurity_FollowsTheRequestScheme(string baseAddress, bool secure)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory(s => s["Auth__CookieSecure"] = "auto");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
            BaseAddress = new Uri(baseAddress),
        });

        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var sessionCookie = Assert.Single(login.Headers.GetValues("Set-Cookie"));
        Assert.Equal(secure, sessionCookie.Contains("; secure", StringComparison.OrdinalIgnoreCase));
    }

    // Browser errors reach the API's log, but only from a signed-in page.
    [Fact]
    public async Task ClientErrorReport_IsTakenFromASignedInPageOnly()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var report = new { message = "TypeError: x is undefined", stack = "at a (index.js:1:2)", page = "/map", source = "index.js:1:2" };

        var anonymous = await client.PostAsJsonAsync("/api/client-errors", report, ct);
        await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        var signedIn = await client.PostAsJsonAsync("/api/client-errors", report, ct);
        var empty = await client.PostAsJsonAsync("/api/client-errors", new { message = " " }, ct);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, signedIn.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
    }

    // NaN binds from the query string and slips past range comparisons; it once reached the tile
    // maths as tile (0,0) and was fetched and cached upstream.
    [Theory]
    [InlineData("/api/map/charging-stations?lat=NaN&lng=5&distanceKm=10&minPowerKw=0&maxPowerKw=350", "map.coordinatesOutOfRange")]
    [InlineData("/api/map/poi?type=fuel&vehicleType=hev&lat=52&lng=Infinity&radiusKm=10", "map.coordinatesOutOfRange")]
    [InlineData("/api/map/poi?type=fuel&vehicleType=hev&lat=52&lng=5&radiusKm=NaN", "map.radiusOutOfRange")]
    public async Task MapQuery_WithANonFiniteNumber_IsRefused(string url, string code)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);

        var response = await client.GetAsync(url, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, await ProblemCodeAsync(response, ct));
    }

    [Fact]
    public async Task GlobalRateLimit_RejectsRequests_PastTheConfiguredBudget()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory(
            settings => settings["RateLimits__GlobalPerMinute"] = "1");
        using var client = CreateClient(factory);

        var allowed = await client.GetAsync("/api/auth/config", ct);
        var rejected = await client.GetAsync("/api/auth/config", ct);

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
    }

    // Ten tries per five minutes per address: enough for typos, too few to guess a password.
    [Fact]
    public async Task LoginRateLimit_RefusesTheEleventhTry()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);

        var answers = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 11; attempt++)
        {
            var response = await client.PostAsJsonAsync(
                "/api/auth/login", new { username = DemoUsername, password = "wrong", rememberMe = false }, ct);
            answers.Add(response.StatusCode);
        }

        Assert.All(answers.Take(10), status => Assert.Equal(HttpStatusCode.Unauthorized, status));
        Assert.Equal(HttpStatusCode.TooManyRequests, answers[10]);
    }

    [Fact]
    public async Task GlobalRateLimit_FailsStartup_WhenTheBudgetLocksEveryoneOut()
    {
        await using var factory = CreatePasswordOnlyFactory(
            settings => settings["RateLimits__GlobalPerMinute"] = "0");

        // The entry point logs the reason and exits, so the host never reaches the test server:
        // a budget that would reject every request stops the app instead of silently breaking it.
        Assert.Throws<InvalidOperationException>(() => CreateClient(factory));
    }
}
