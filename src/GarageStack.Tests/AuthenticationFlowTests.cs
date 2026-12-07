using System.Net;
using System.Text.Json;
using GarageStack.Api;
using GarageStack.Api.Authentication;
using GarageStack.Api.Endpoints;
using GarageStack.Api.Services;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data.Demo;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit.Sdk;

namespace GarageStack.Tests;

/// <summary>
/// Drives the real ASP.NET Core authentication stack end to end against
/// <see cref="FakeIdentityProvider"/>: challenge, provider round-trip, code redemption over the
/// backchannel, claim mapping, the session cookie, and logout revocation.
///
/// All host-starting tests live in this one class on purpose. Demo mode shares a single in-memory
/// database across hosts, and xUnit runs classes in parallel but the tests inside a class
/// sequentially, so keeping them together avoids two hosts seeding that database at once.
/// </summary>
public partial class AuthenticationFlowTests
{
    private const string DemoUsername = "demo";
    private const string DemoPassword = "demo-password";

    private static void RequireTelemetryCapture()
    {
        var configuredPath = Environment.GetEnvironmentVariable("DEMO_TELEMETRY_CSV");
        var telemetryFile = string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(RepositoryFiles.PathOf("telemetry"), "telemetry.csv")
            : configuredPath;
        if (!File.Exists(telemetryFile))
            throw SkipException.ForSkip("This test requires the local telemetry CSV.");
    }

    // ── OIDC: challenge ───────────────────────────────────────────────────────

    [Fact]
    public async Task OidcLogin_RedirectsToProvider_WithAuthorizationCodeFlowAndPkce()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        await using var factory = CreateOidcFactory(idp);
        using var client = CreateClient(factory);

        var response = await client.GetAsync("/api/auth/oidc/login?returnUrl=/map", ct);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);

        var location = response.Headers.Location!;
        Assert.Equal($"{FakeIdentityProvider.IssuerUrl}/authorize", location.GetLeftPart(UriPartial.Path));

        var query = QueryHelpers.ParseQuery(location.Query);
        Assert.Equal(FakeIdentityProvider.ClientId, query["client_id"]);
        Assert.Equal("code", query["response_type"]);
        // The handler leaves response_mode out when it matches the default for the response type,
        // and "query" is the default for "code" -- so the parameter being absent is exactly what
        // confirms this is not form_post, whose cross-site POST back carries no Lax cookies.
        Assert.Equal("query", query.TryGetValue("response_mode", out var responseMode) ? responseMode.ToString() : "query");
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.False(string.IsNullOrWhiteSpace(query["code_challenge"]));
        Assert.False(string.IsNullOrWhiteSpace(query["state"]));
        Assert.False(string.IsNullOrWhiteSpace(query["nonce"]));
        Assert.Equal($"http://localhost{OidcOptions.CallbackPath}", query["redirect_uri"]);
        Assert.Contains("openid", query["scope"].ToString().Split(' '));
    }

    [Fact]
    public async Task OidcLogin_UsesConfiguredRedirectUri_WhenSet()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        await using var factory = CreateOidcFactory(idp, settings =>
            settings["Oidc__RedirectUri"] = $"https://garage.example.com{OidcOptions.CallbackPath}");
        using var client = CreateClient(factory);

        var response = await client.GetAsync("/api/auth/oidc/login", ct);

        var query = QueryHelpers.ParseQuery(response.Headers.Location!.Query);
        Assert.Equal($"https://garage.example.com{OidcOptions.CallbackPath}", query["redirect_uri"]);
    }

    [Fact]
    public async Task OidcLogin_WhenTheProviderRefusesTheClient_RedirectsToLoginInsteadOfFailing()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider { RejectPushedAuthorizationRequests = true };
        await using var factory = CreateOidcFactory(idp);
        using var client = CreateClient(factory);

        var response = await client.GetAsync("/api/auth/oidc/login", ct);

        // A wrong client secret or client authentication method must not leave a browser
        // navigation staring at a JSON 500 -- and with auto-login on, looping through them.
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/login?error=oidc_failed", response.Headers.Location!.OriginalString);
    }

    // ── OIDC: callback ────────────────────────────────────────────────────────

    [Fact]
    public async Task OidcCallback_SignsInAndRedirectsToReturnUrl()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        idp.UserInfoClaims["preferred_username"] = "alice";
        idp.UserInfoClaims["email"] = "alice@example.com";

        await using var factory = CreateOidcFactory(idp);
        using var client = CreateClient(factory);

        var callback = await SignInAsync(client, idp, "/map", ct);

        Assert.Equal(HttpStatusCode.Found, callback.StatusCode);
        Assert.Equal("/map", callback.Headers.Location!.OriginalString);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me", ct);
        Assert.Equal("alice", me!.Username);
        Assert.NotNull(me.ExpiresAtUtc);
    }

    [Fact]
    public async Task OidcCallback_RedeemsTheCodeWithPkceVerifierAndClientSecret()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        await using var factory = CreateOidcFactory(idp);
        using var client = CreateClient(factory);

        await SignInAsync(client, idp, "/", ct);

        Assert.NotNull(idp.LastTokenRequestBody);
        Assert.Contains("grant_type=authorization_code", idp.LastTokenRequestBody);
        Assert.Contains("code=test-auth-code", idp.LastTokenRequestBody);
        Assert.Contains("code_verifier=", idp.LastTokenRequestBody);
        Assert.Contains(FakeIdentityProvider.ClientSecret, idp.LastTokenRequestBody);
    }

    [Fact]
    public async Task OidcCallback_RejectsNonLocalReturnUrl()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        await using var factory = CreateOidcFactory(idp);
        using var client = CreateClient(factory);

        var callback = await SignInAsync(client, idp, "https://evil.example.com/steal", ct);

        // Signed in, but sent to the app's own start page instead of the attacker's site.
        Assert.Equal(LocalRedirect.Default, callback.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task OidcCallback_WithUnknownState_RedirectsToLoginWithError()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        await using var factory = CreateOidcFactory(idp);
        using var client = CreateClient(factory);

        // No challenge first, so there is no correlation cookie backing this state.
        var callback = await client.GetAsync($"{OidcOptions.CallbackPath}?code=abc&state=made-up", ct);

        Assert.Equal(HttpStatusCode.Found, callback.StatusCode);
        Assert.Equal("/login?error=oidc_failed", callback.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task OidcCallback_RejectsAnIdTokenSignedWithAnUnpublishedKey()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider { SignWithUntrustedKey = true };
        await using var factory = CreateOidcFactory(idp);
        using var client = CreateClient(factory);

        var callback = await SignInAsync(client, idp, "/", ct);

        Assert.Equal("/login?error=oidc_failed", callback.Headers.Location!.OriginalString);

        var me = await client.GetAsync("/api/auth/me", ct);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    // ── OIDC: access restrictions ─────────────────────────────────────────────

    [Fact]
    public async Task OidcCallback_AllowsUserInAllowedGroup_FromUserInfo()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        idp.UserInfoClaims["preferred_username"] = "bob";
        idp.UserInfoClaims["groups"] = new[] { "media", "garagestack-users" };

        await using var factory = CreateOidcFactory(idp, settings =>
            settings["Oidc__AllowedGroups"] = "garagestack-users");
        using var client = CreateClient(factory);

        var callback = await SignInAsync(client, idp, "/", ct);

        Assert.Equal(LocalRedirect.Default, callback.Headers.Location!.OriginalString);
        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me", ct);
        Assert.Equal("bob", me!.Username);
    }

    [Fact]
    public async Task OidcCallback_AllowsUserInAllowedGroup_FromIdToken()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        idp.IdTokenClaims["preferred_username"] = "carol";
        idp.IdTokenClaims["groups"] = new[] { "garagestack-users" };

        await using var factory = CreateOidcFactory(idp, settings =>
            settings["Oidc__AllowedGroups"] = "garagestack-users");
        using var client = CreateClient(factory);

        await SignInAsync(client, idp, "/", ct);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me", ct);
        Assert.Equal("carol", me!.Username);
    }

    [Fact]
    public async Task OidcCallback_DeniesUserOutsideAllowedGroups()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        idp.UserInfoClaims["preferred_username"] = "mallory";
        idp.UserInfoClaims["groups"] = new[] { "photos" };

        await using var factory = CreateOidcFactory(idp, settings =>
            settings["Oidc__AllowedGroups"] = "garagestack-users");
        using var client = CreateClient(factory);

        var callback = await SignInAsync(client, idp, "/", ct);

        Assert.Equal("/login?error=access_denied", callback.Headers.Location!.OriginalString);

        var me = await client.GetAsync("/api/auth/me", ct);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    // ── Session handling ──────────────────────────────────────────────────────

    [Fact]
    public async Task Logout_RevokesTheSession_SoACopiedCookieStopsWorking()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        idp.UserInfoClaims["preferred_username"] = "dave";

        await using var factory = CreateOidcFactory(idp);
        using var client = CreateClient(factory);

        var callback = await SignInAsync(client, idp, "/", ct);
        var sessionCookie = ExtractSessionCookie(callback);

        var logout = await client.PostAsync("/api/auth/logout", content: null, ct);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        // Replay the cookie captured before logout, the way a stolen copy would.
        using var replay = CreateClient(factory, handleCookies: false);
        replay.DefaultRequestHeaders.Add("Cookie", $"{AuthEndpoints.CookieName}={sessionCookie}");

        var me = await replay.GetAsync("/api/auth/me", ct);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithoutSession_Returns401RatherThanRedirecting()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        await using var factory = CreateOidcFactory(idp);
        using var client = CreateClient(factory);

        var response = await client.GetAsync("/api/auth/me", ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    // A subject of its own: the demo database outlives each host, and raising the generation of an
    // account other tests sign in as would sign those out too.
    [Fact]
    public async Task SignOutOthers_KeepsThisSession_AndSignsOutTheAccountsOtherDevices()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider { Subject = $"subject-{Guid.NewGuid():N}" };
        await using var factory = CreateOidcFactory(idp);
        using var laptop = CreateClient(factory);
        using var phone = CreateClient(factory);
        await SignInAsync(laptop, idp, "/", ct);
        await SignInAsync(phone, idp, "/", ct);
        var before = await laptop.GetFromJsonAsync<MeResponse>("/api/auth/me", ct);

        var signOut = await laptop.PostAsync("/api/auth/sessions/sign-out-others", content: null, ct);

        Assert.Equal(HttpStatusCode.NoContent, signOut.StatusCode);
        var after = await laptop.GetFromJsonAsync<MeResponse>("/api/auth/me", ct);
        // Still signed in, and still until the same moment the page was told at sign-in.
        Assert.Equal(before!.ExpiresAtUtc, after!.ExpiresAtUtc);
        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/auth/me", ct)).StatusCode);

        // Signing in again on the phone works as before.
        await SignInAsync(phone, idp, "/", ct);
        Assert.Equal(HttpStatusCode.OK, (await phone.GetAsync("/api/auth/me", ct)).StatusCode);
    }

    [Fact]
    public async Task SignOutOthers_IsRefusedToAnApiToken()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        var created = await session.PostAsJsonAsync("/api/tokens", new { name = "Script" }, ct);
        var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
        using var bearer = CreateClient(factory, handleCookies: false);
        bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var signOut = await bearer.PostAsync("/api/auth/sessions/sign-out-others", content: null, ct);

        Assert.Equal(HttpStatusCode.Forbidden, signOut.StatusCode);
        Assert.Equal("token.readOnly", await ProblemCodeAsync(signOut, ct));
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync("/api/auth/me", ct)).StatusCode);
    }

    [Fact]
    public async Task Me_NamesTheProvider_AndWarnsWhenEveryProviderAccountMaySignIn()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        await using var factory = CreateOidcFactory(idp, settings => settings["Oidc__ProviderName"] = "Authentik");
        using var client = CreateClient(factory);
        await SignInAsync(client, idp, "/", ct);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me", ct);

        Assert.Equal(SignInMethods.Oidc, me!.SignInMethod);
        Assert.Equal("Authentik", me.ProviderName);
        Assert.Equal([AuthNotices.OidcOpenAccess], me.Notices);
    }

    // ── Sign-in method discovery ──────────────────────────────────────────────

    [Fact]
    public async Task AuthConfig_ReportsOidc_AndHidesPasswordLogin_WhenOidcIsConfigured()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        await using var factory = CreateOidcFactory(idp, settings =>
        {
            settings["Oidc__ProviderName"] = "Authentik";
            settings["Oidc__AutoLogin"] = "true";
            // Configured, but OIDC takes precedence.
            settings["Auth__Username"] = DemoUsername;
            settings["Auth__Password"] = DemoPassword;
        });
        using var client = CreateClient(factory);

        var config = await client.GetFromJsonAsync<AuthConfigResponse>("/api/auth/config", ct);

        Assert.True(config!.OidcEnabled);
        Assert.True(config.OidcAutoLogin);
        Assert.Equal("Authentik", config.OidcProviderName);
        Assert.False(config.PasswordLoginEnabled);
    }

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

    // Through the whole stack: a demo trip's elevation profile is its own fixes' heights, in its
    // time span, and a trip the car does not have has none.
    [Fact]
    public async Task TripElevation_IsTheTripsOwnProfile_AndUnknownTripsHaveNone()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var vin = (await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct))[0].GetProperty("vin").GetString();
        var logUrl = $"/api/vehicles/{vin}/trips/log?from={DateTimeOffset.UtcNow.AddDays(-60):O}&to={DateTimeOffset.UtcNow:O}"
            .Replace("+", "%2B", StringComparison.Ordinal);
        var trip = (await client.GetFromJsonAsync<List<TripLogEntry>>(logUrl, ct))![0];

        var heights = await client.GetFromJsonAsync<List<ElevationReading>>($"/api/vehicles/{vin}/trips/{trip.Id}/elevation", ct);
        var missing = await client.GetAsync($"/api/vehicles/{vin}/trips/999999/elevation", ct);

        Assert.NotNull(heights);
        Assert.True(heights.Count > 1);
        Assert.All(heights, h => Assert.InRange(h.RecordedAt, trip.StartedAt, trip.EndedAt));
        Assert.Equal(heights.OrderBy(h => h.RecordedAt), heights);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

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

    // Through the whole stack: setting home and work labels an unclassified demo trip between them
    // straight away, a second home is refused, and removing them takes the label off again. Places are removed at the end,
    // since the demo database is shared by every host in this run.
    [Fact]
    public async Task CommutePlaces_LabelTheTripBetweenThem_AndRemovingThemUndoesIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var vehicles = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
        var vin = vehicles[0].GetProperty("vin").GetString();
        // The demo ZS EV takes a charge target, so its list entry says so.
        Assert.True(vehicles[0].GetProperty("supportsTargetSoc").GetBoolean());
        var logUrl = $"/api/vehicles/{vin}/trips/log?from={DateTimeOffset.UtcNow.AddDays(-60):O}&to={DateTimeOffset.UtcNow:O}"
            .Replace("+", "%2B", StringComparison.Ordinal);
        async Task<TripLogEntry> EntryAsync(long id) =>
            (await client.GetFromJsonAsync<List<TripLogEntry>>(logUrl, ct))!.Single(e => e.Id == id);

        var open = (await client.GetFromJsonAsync<List<TripLogEntry>>(logUrl, ct))!.First(e => e.Purpose is null);
        var placesUrl = $"/api/vehicles/{vin}/commute-places";

        var home = await (await client.PostAsJsonAsync(placesUrl,
            new { kind = "home", latitude = open.StartLatitude, longitude = open.StartLongitude }, ct))
            .Content.ReadFromJsonAsync<CommutePlaceChange>(ct);
        var work = await (await client.PostAsJsonAsync(placesUrl,
            new { kind = "work", label = "Office", latitude = open.EndLatitude, longitude = open.EndLongitude, radiusMeters = 300 }, ct))
            .Content.ReadFromJsonAsync<CommutePlaceChange>(ct);
        var secondHome = await client.PostAsJsonAsync(placesUrl,
            new { kind = "home", latitude = open.EndLatitude, longitude = open.EndLongitude }, ct);

        Assert.Equal(0, home!.Marked);
        Assert.True(work!.Marked >= 1);
        Assert.Equal(HttpStatusCode.BadRequest, secondHome.StatusCode);
        Assert.Equal("commutePlace.homeExists", await ProblemCodeAsync(secondHome, ct));
        Assert.Equal(new CommutePlaceDto(work.Place!.Id, CommutePlaceKind.Work, "Office", open.EndLatitude, open.EndLongitude, 300, false), work.Place);

        // A place notifies only once asked to, and a change that does not mention it keeps it.
        var notifying = await (await client.PutAsJsonAsync($"{placesUrl}/{work.Place.Id}",
            new { kind = "work", label = "Office", latitude = open.EndLatitude, longitude = open.EndLongitude, radiusMeters = 300, notify = true }, ct))
            .Content.ReadFromJsonAsync<CommutePlaceChange>(ct);
        var moved = await (await client.PutAsJsonAsync($"{placesUrl}/{work.Place.Id}",
            new { kind = "work", label = "Office", latitude = open.EndLatitude, longitude = open.EndLongitude, radiusMeters = 350 }, ct))
            .Content.ReadFromJsonAsync<CommutePlaceChange>(ct);
        Assert.True(notifying!.Place!.Notify);
        Assert.True(moved!.Place!.Notify);
        var labelled = await EntryAsync(open.Id);
        Assert.Equal(TripPurpose.Commute, labelled.Purpose);
        Assert.True(labelled.PurposeIsAutomatic);

        await client.DeleteAsync($"{placesUrl}/{home.Place!.Id}", ct);
        var removed = await (await client.DeleteAsync($"{placesUrl}/{work.Place.Id}", ct))
            .Content.ReadFromJsonAsync<CommutePlaceChange>(ct);

        Assert.Null(removed!.Place);
        Assert.Null((await EntryAsync(open.Id)).Purpose);
        Assert.Empty((await client.GetFromJsonAsync<List<CommutePlaceDto>>(placesUrl, ct))!);
    }

    // Through the whole stack, on the demo's trips: hiding needs a yes or no, hides the trip from
    // the map and keeps it in the log, the compact format serves the same trips, and a merge leaves
    // one trip where there were two.
    [Fact]
    public async Task Trips_CanBeHiddenAndShownAgain_AndJoinedWithTheNextOne()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var vin = (await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct))[0].GetProperty("vin").GetString();
        string Url(string path) => $"/api/vehicles/{vin}/trips{path}?from={DateTimeOffset.UtcNow.AddDays(-60):O}&to={DateTimeOffset.UtcNow:O}"
            .Replace("+", "%2B", StringComparison.Ordinal);
        var log = (await client.GetFromJsonAsync<List<TripLogEntry>>(Url("/log"), ct))!;
        var (first, second) = (log[0], log[1]);

        var unsaid = await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/{first.Id}/hidden", new { }, ct);
        var hidden = await (await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/{first.Id}/hidden", new { hidden = true }, ct))
            .Content.ReadFromJsonAsync<TripLogEntry>(ct);
        var mapWhileHidden = (await client.GetFromJsonAsync<List<JsonElement>>(Url(""), ct))!;
        var compactWhileHidden = (await client.GetFromJsonAsync<List<JsonElement>>($"{Url("")}&format=compact", ct))!;
        var unknownFormat = await client.GetAsync($"{Url("")}&format=gpx", ct);
        await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/{first.Id}/hidden", new { hidden = false }, ct);
        var merge = await client.PostAsync($"/api/vehicles/{vin}/trips/{first.Id}/merge-next", null, ct);
        var merged = await merge.Content.ReadFromJsonAsync<TripLogEntry>(ct);
        var logAfter = (await client.GetFromJsonAsync<List<TripLogEntry>>(Url("/log"), ct))!;

        Assert.Equal(HttpStatusCode.BadRequest, unsaid.StatusCode);
        Assert.Equal("trip.hiddenRequired", await ProblemCodeAsync(unsaid, ct));
        Assert.True(hidden!.IsHidden);
        // The trip being driven has no id yet.
        Assert.DoesNotContain(mapWhileHidden, t => t.GetProperty("id") is { ValueKind: JsonValueKind.Number } id && id.GetInt64() == first.Id);
        // The compact format is the same trips, the fixes packed.
        Assert.Equal(mapWhileHidden.Select(t => t.GetProperty("startedAt").GetDateTime()), compactWhileHidden.Select(t => t.GetProperty("startedAt").GetDateTime()));
        Assert.All(compactWhileHidden.Zip(mapWhileHidden), pair =>
        {
            var (compactTrip, plainTrip) = pair;
            var fixes = plainTrip.GetProperty("points").EnumerateArray().ToList();
            var line = PolylineCodec.Decode(compactTrip.GetProperty("line").GetString());
            var intervals = compactTrip.GetProperty("intervalsMs").EnumerateArray().Select(i => i.GetInt64()).ToList();
            var speeds = compactTrip.GetProperty("speeds").EnumerateArray().ToList();
            Assert.Equal(fixes.Count, line.Count);
            var at = compactTrip.GetProperty("startedAt").GetDateTime();
            for (var i = 0; i < fixes.Count; i++)
            {
                at = at.AddMilliseconds(intervals[i]);
                Assert.Equal(fixes[i].GetProperty("recordedAt").GetDateTime(), at, TimeSpan.FromMilliseconds(1));
                Assert.Equal(fixes[i].GetProperty("latitude").GetDouble(), line[i].Lat, 6);
                Assert.Equal(fixes[i].GetProperty("longitude").GetDouble(), line[i].Lng, 6);
                Assert.Equal(fixes[i].GetProperty("speed").ToString(), speeds[i].ToString());
            }
        });
        Assert.Equal(HttpStatusCode.BadRequest, unknownFormat.StatusCode);
        Assert.Equal("trip.unknownFormat", await ProblemCodeAsync(unknownFormat, ct));
        Assert.Equal(HttpStatusCode.OK, merge.StatusCode);
        Assert.Equal((first.StartedAt, second.EndedAt), (merged!.StartedAt, merged.EndedAt));
        Assert.Equal(log.Count - 1, logAfter.Count);
        Assert.DoesNotContain(logAfter, e => e.Id == second.Id);
    }

    // The demo car's favourite routes come with their runs; one is saved, changed and removed again,
    // and what does not fit is refused with its code.
    [Fact]
    public async Task FavouriteRoutes_AreListedWithTheirRuns_AndCanBeSavedChangedAndRemoved()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var vin = (await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct))[0].GetProperty("vin").GetString();
        var url = $"/api/vehicles/{vin}/favourite-routes";

        var seeded = (await client.GetFromJsonAsync<List<JsonElement>>(url, ct))!;
        var firstId = seeded[0].GetProperty("id").GetInt32();
        var runs = await client.GetFromJsonAsync<JsonElement>($"{url}/{firstId}/runs", ct);
        var unknownRuns = await client.GetAsync($"{url}/999999/runs", ct);

        var unnamed = await client.PostAsJsonAsync(url, new { name = " ", startLatitude = 52.0, startLongitude = 5.0, endLatitude = 52.1, endLongitude = 5.0 }, ct);
        var tooWide = await client.PostAsJsonAsync(url, new { name = "Wide", startLatitude = 52.0, startLongitude = 5.0, endLatitude = 52.1, endLongitude = 5.0, radiusMeters = 5000 }, ct);
        var offEarth = await client.PostAsJsonAsync(url, new { name = "Nowhere", startLatitude = 95.0, startLongitude = 5.0, endLatitude = 52.1, endLongitude = 5.0 }, ct);
        var created = await (await client.PostAsJsonAsync(url, new
        {
            name = "  Back roads  ",
            startLatitude = 52.0,
            startLongitude = 5.0,
            endLatitude = 52.1,
            endLongitude = 5.0,
            notify = true,
        }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var id = created.GetProperty("id").GetInt32();
        var changed = await (await client.PutAsJsonAsync($"{url}/{id}", new
        {
            name = "Back roads",
            startLatitude = 52.0,
            startLongitude = 5.0,
            endLatitude = 52.1,
            endLongitude = 5.0,
            radiusMeters = 500,
            bothWays = false,
        }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var removed = await client.DeleteAsync($"{url}/{id}", ct);
        var removedAgain = await client.DeleteAsync($"{url}/{id}", ct);
        var after = (await client.GetFromJsonAsync<List<JsonElement>>(url, ct))!;

        Assert.Equal(2, seeded.Count);
        Assert.All(seeded, route => Assert.True(route.GetProperty("summary").GetProperty("runs").GetInt32() >= 2));
        Assert.Equal(seeded[0].GetProperty("summary").GetProperty("runs").GetInt32(), runs.GetProperty("runs").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, unknownRuns.StatusCode);
        Assert.Equal("favouriteRoute.nameRequired", await ProblemCodeAsync(unnamed, ct));
        Assert.Equal("favouriteRoute.invalidRadius", await ProblemCodeAsync(tooWide, ct));
        Assert.Equal("favouriteRoute.invalidPosition", await ProblemCodeAsync(offEarth, ct));
        Assert.Equal("Back roads", created.GetProperty("name").GetString());
        Assert.Equal((250, true), (created.GetProperty("radiusMeters").GetInt32(), created.GetProperty("bothWays").GetBoolean()));
        Assert.Equal(0, created.GetProperty("summary").GetProperty("runs").GetInt32());
        Assert.Equal((500, false), (changed.GetProperty("radiusMeters").GetInt32(), changed.GetProperty("bothWays").GetBoolean()));
        // Asked for when saved, and kept by a change that leaves it out.
        Assert.True(created.GetProperty("notify").GetBoolean());
        Assert.True(changed.GetProperty("notify").GetBoolean());
        Assert.False(seeded[0].GetProperty("notify").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, removedAgain.StatusCode);
        Assert.Equal(seeded.Select(r => r.GetProperty("id").GetInt32()), after.Select(r => r.GetProperty("id").GetInt32()));
    }

    // A star is set and taken off through the API, and the log shows it; a request without a
    // value, or for a trip the car does not have, is refused.
    [Fact]
    public async Task Trips_CanBeStarredAndUnstarred()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var vin = (await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct))[0].GetProperty("vin").GetString();
        var logUrl = $"/api/vehicles/{vin}/trips/log?from={DateTimeOffset.UtcNow.AddDays(-60):O}&to={DateTimeOffset.UtcNow:O}"
            .Replace("+", "%2B", StringComparison.Ordinal);
        var trip = (await client.GetFromJsonAsync<List<TripLogEntry>>(logUrl, ct))!.First(e => !e.IsFavourite);

        var unsaid = await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/{trip.Id}/favourite", new { }, ct);
        var unknown = await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/999999/favourite", new { favourite = true }, ct);
        var starred = await (await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/{trip.Id}/favourite", new { favourite = true }, ct))
            .Content.ReadFromJsonAsync<TripLogEntry>(ct);
        var logWhileStarred = (await client.GetFromJsonAsync<List<TripLogEntry>>(logUrl, ct))!;
        var unstarred = await (await client.PutAsJsonAsync($"/api/vehicles/{vin}/trips/{trip.Id}/favourite", new { favourite = false }, ct))
            .Content.ReadFromJsonAsync<TripLogEntry>(ct);

        Assert.Equal(HttpStatusCode.BadRequest, unsaid.StatusCode);
        Assert.Equal("trip.favouriteRequired", await ProblemCodeAsync(unsaid, ct));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.True(starred!.IsFavourite);
        Assert.True(logWhileStarred.Single(e => e.Id == trip.Id).IsFavourite);
        Assert.False(unstarred!.IsFavourite);
    }



    // The statistics page asks for its period by local day, however long it is.
    [Fact]
    public async Task DailyStats_ServeEveryDayOfThePeriod_InTheBrowsersZone()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var vin = (await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct))[0].GetProperty("vin").GetString();

        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        var from = today.AddDays(-399);
        var stats = await client.GetFromJsonAsync<List<DailyStat>>(
            $"/api/vehicles/{vin}/stats/daily?from={from:yyyy-MM-dd}&to={today:yyyy-MM-dd}&timeZone=Europe/Amsterdam", ct);

        Assert.Equal(400, stats!.Count);
        Assert.Equal(from, stats[0].Date);
        // The demo car reports a month of history, so recent days carry figures.
        Assert.Contains(stats, s => s.EvSocPercent is not null);

        var unknownZone = await client.GetAsync($"/api/vehicles/{vin}/stats/daily?timeZone=Mars/Olympus_Mons", ct);
        Assert.Equal(HttpStatusCode.BadRequest, unknownZone.StatusCode);
        Assert.Contains("stats.timeZoneUnknown", await unknownZone.Content.ReadAsStringAsync(ct));

        // The raw history it replaces is gone.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/vehicles/{vin}/history", ct)).StatusCode);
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
    }

    [Fact]
    public async Task PasswordLogin_IsRejected_WhenOidcIsConfigured()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        await using var factory = CreateOidcFactory(idp, settings =>
        {
            settings["Auth__Username"] = DemoUsername;
            settings["Auth__Password"] = DemoPassword;
        });
        using var client = CreateClient(factory);

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PasswordLogin_WorksAlongsideOidc_WhenExplicitlyEnabled()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider();
        await using var factory = CreateOidcFactory(idp, settings =>
        {
            settings["Auth__Username"] = DemoUsername;
            settings["Auth__Password"] = DemoPassword;
            settings["Auth__PasswordLoginEnabled"] = "true";
        });
        using var client = CreateClient(factory);

        var config = await client.GetFromJsonAsync<AuthConfigResponse>("/api/auth/config", ct);
        Assert.True(config!.OidcEnabled);
        Assert.True(config.PasswordLoginEnabled);

        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me", ct);
        Assert.Equal(DemoUsername, me!.Username);
    }

    // ── Password login fallback (no provider configured) ──────────────────────

    [Fact]
    public async Task AuthConfig_ReportsPasswordLogin_WhenNoProviderIsConfigured()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);

        var config = await client.GetFromJsonAsync<AuthConfigResponse>("/api/auth/config", ct);

        Assert.True(config!.PasswordLoginEnabled);
        Assert.False(config.OidcEnabled);
        Assert.Null(config.OidcProviderName);
    }

    [Fact]
    public async Task PasswordLogin_SignsIn_WhenNoProviderIsConfigured()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);

        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me", ct);
        Assert.Equal(DemoUsername, me!.Username);
        Assert.Equal(SignInMethods.Password, me.SignInMethod);
        Assert.Null(me.ProviderName);
        Assert.Empty(me.Notices);
    }

    [Fact]
    public async Task PasswordLogin_TakesItsCredentialsFromTheDeploymentsVariables()
    {
        // AUTH_USERNAME and AUTH_PASSWORD as compose and the Unraid template pass them, with no
        // Auth__Username form anywhere: the host reads the deployment's own names.
        var ct = TestContext.Current.CancellationToken;
        var settings = BaseSettings();
        settings["AUTH_USERNAME"] = DemoUsername;
        settings["AUTH_PASSWORD"] = DemoPassword;
        await using var factory = new TestApiFactory(settings, idp: null);
        using var client = CreateClient(factory);

        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task PasswordLogin_WithWrongPassword_IsUnauthorized()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);

        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = "wrong", rememberMe = false },
            ct);

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task OidcLogin_IsNotFound_WhenNoProviderIsConfigured()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);

        var response = await client.GetAsync("/api/auth/oidc/login", ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ── Error answers ─────────────────────────────────────────────────────────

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

    // ── Endpoints end to end ──────────────────────────────────────────────────

    private const string DemoVin = "DEMOVIN0000012345";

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
        Assert.All(curve.EnumerateArray(), point => Assert.InRange(point.GetProperty("powerKw").GetDouble(), 0.5, 150));

        var noStart = await client.GetAsync($"{url}/power", ct);
        Assert.Equal("range.fromRequired", await ProblemCodeAsync(noStart, ct));
    }

    // An item's whole life: added, listed, a service logged against it, removed with its log.
    // The demo database is shared by every host in this class, so the item has a name of its own.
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

    [Theory]
    [InlineData("lock", """{"value":"maybe"}""", "command.invalidValue")]
    [InlineData("fly", """{"value":"now"}""", "command.unknown")]
    [InlineData("lock", "{}", "command.valueMissing")]
    [InlineData("lock", """{"value":1}""", "command.valueNotText")]
    [InlineData("lock", """{"value":" "}""", "command.valueEmpty")]
    public async Task Command_IsRefusedWithTheReason(string command, string body, string code)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var response = await client.PostAsync(
            $"/api/vehicles/{DemoVin}/commands/{command}",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
            ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, await ProblemCodeAsync(response, ct));
    }

    [Fact]
    public async Task Command_IsSentOnTheGatewaysTopic()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var response = await client.PostAsJsonAsync($"/api/vehicles/{DemoVin}/commands/lock", new { value = "True" }, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var sent = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.EndsWith($"/vehicles/{DemoVin}/doors/locked/set", sent.GetProperty("topic").GetString());
    }

    // Off until the user says the car has one: the command is refused, and goes out on the
    // gateway's tailgate topic once switched on. A read-only token cannot switch it. The demo car
    // is switched back off at the end, since every host in this run shares it.
    [Fact]
    public async Task PowerTailgate_IsSentOnlyOnceSwitchedOn_AndTokensCannotSwitchIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var settingUrl = $"/api/vehicles/{DemoVin}/power-tailgate";
        var commandUrl = $"/api/vehicles/{DemoVin}/commands/power-tailgate";

        try
        {
            var before = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
            var refused = await client.PostAsJsonAsync(commandUrl, new { value = "open" }, ct);

            Assert.False(before[0].GetProperty("hasPowerTailgate").GetBoolean());
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal("command.unsupported", await ProblemCodeAsync(refused, ct));

            var switched = await client.PutAsJsonAsync(settingUrl, new { enabled = true }, ct);
            var after = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
            var sent = await client.PostAsJsonAsync(commandUrl, new { value = "open" }, ct);

            Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
            Assert.True((await switched.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("enabled").GetBoolean());
            Assert.True(after[0].GetProperty("hasPowerTailgate").GetBoolean());
            Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
            Assert.EndsWith($"/vehicles/{DemoVin}/doors/boot/powerTailgate/set",
                (await sent.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("topic").GetString());

            var created = await client.PostAsJsonAsync("/api/tokens", new { name = "Tailgate" }, ct);
            var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
            using var bearer = CreateClient(factory, handleCookies: false);
            bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            var write = await bearer.PutAsJsonAsync(settingUrl, new { enabled = false }, ct);

            Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
            Assert.Equal("token.readOnly", await ProblemCodeAsync(write, ct));
        }
        finally
        {
            await client.PutAsJsonAsync(settingUrl, new { enabled = false }, ct);
        }
    }

    // The demo ZS EV reports SWH 1. Switched off, as the owner of a Marvel R (no code, no heated
    // wheel) would: the list says so, the status leaves the reading out and the command is refused.
    // Switched back on at the end, since every host in this run shares the demo car.
    [Fact]
    public async Task SteeringWheelHeating_SwitchedOff_HidesTheReadingAndRefusesTheCommand()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var settingUrl = $"/api/vehicles/{DemoVin}/steering-wheel-heating";
        var commandUrl = $"/api/vehicles/{DemoVin}/commands/steering-wheel-heating";

        try
        {
            var before = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
            var statusBefore = await client.GetFromJsonAsync<JsonElement>($"/api/vehicles/{DemoVin}/status", ct);

            Assert.True(before[0].GetProperty("hasSteeringWheelHeating").GetBoolean());
            Assert.Equal(JsonValueKind.False, statusBefore.GetProperty("steeringWheelHeating").ValueKind);

            var switched = await client.PutAsJsonAsync(settingUrl, new { enabled = false }, ct);
            var after = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
            var statusAfter = await client.GetFromJsonAsync<JsonElement>($"/api/vehicles/{DemoVin}/status", ct);
            var refused = await client.PostAsJsonAsync(commandUrl, new { value = "true" }, ct);

            Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
            Assert.False((await switched.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("enabled").GetBoolean());
            Assert.False(after[0].GetProperty("hasSteeringWheelHeating").GetBoolean());
            Assert.Equal(JsonValueKind.Null, statusAfter.GetProperty("steeringWheelHeating").ValueKind);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal("command.unsupported", await ProblemCodeAsync(refused, ct));
        }
        finally
        {
            await client.PutAsJsonAsync(settingUrl, new { enabled = true }, ct);
        }
    }

    // The demo ZS EV, with no settings of its own and no deployment defaults configured: every
    // A run's whole life: started at the car's default, extended, stopped by switching climate off,
    // and then nothing left to extend.
    [Fact]
    public async Task ClimateRun_StartsAtTheCarsDefault_Extends_AndEndsWhenClimateGoesOff()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var runUrl = $"/api/vehicles/{DemoVin}/climate-run";
        var settingsUrl = $"/api/vehicles/{DemoVin}/settings";

        try
        {
            var settings = await client.PatchAsJsonAsync(settingsUrl, new { climateRunMinutes = 20 }, ct);
            var notAStep = await client.PatchAsJsonAsync(settingsUrl, new { climateRunMinutes = 25 }, ct);
            Assert.Equal(HttpStatusCode.OK, settings.StatusCode);
            Assert.Equal(10, (await settings.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("defaults").GetProperty("climateRunMinutes").GetDouble());
            Assert.Equal(VehicleSettingsRules.ClimateRunStepCode, await ProblemCodeAsync(notAStep, ct));

            var started = await client.PutAsJsonAsync(runUrl, new { mode = "front" }, ct);
            var run = await started.Content.ReadFromJsonAsync<JsonElement>(ct);
            Assert.Equal(HttpStatusCode.OK, started.StatusCode);
            Assert.Equal("front", run.GetProperty("mode").GetString());
            Assert.True(run.GetProperty("active").GetBoolean());
            var startedAt = run.GetProperty("startedAt").GetDateTime();
            Assert.Equal(startedAt.AddMinutes(20), run.GetProperty("until").GetDateTime());
            Assert.Equal(startedAt.AddMinutes(10).AddSeconds(15), run.GetProperty("nextRestartAt").GetDateTime());

            var extended = await client.PostAsync($"{runUrl}/extend", null, ct);
            Assert.Equal(startedAt.AddMinutes(30), (await extended.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("until").GetDateTime());

            var off = await client.PostAsJsonAsync($"/api/vehicles/{DemoVin}/commands/climate", new { value = "off" }, ct);
            var after = await client.GetFromJsonAsync<JsonElement>(runUrl, ct);
            var tooLate = await client.PostAsync($"{runUrl}/extend", null, ct);
            Assert.Equal(HttpStatusCode.OK, off.StatusCode);
            Assert.False(after.GetProperty("active").GetBoolean());
            Assert.Equal("stopped", after.GetProperty("endReason").GetString());
            Assert.Equal(HttpStatusCode.Conflict, tooLate.StatusCode);
            Assert.Equal(ClimateRunEndpoints.NoRunCode, await ProblemCodeAsync(tooLate, ct));

            var badLength = await client.PutAsJsonAsync(runUrl, new { mode = "on", minutes = 15 }, ct);
            Assert.Equal(ClimateRunEndpoints.MinutesInvalidCode, await ProblemCodeAsync(badLength, ct));
            Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(runUrl, ct)).StatusCode);
        }
        finally
        {
            await client.PatchAsJsonAsync(settingsUrl, new { climateRunMinutes = (double?)null }, ct);
            await client.DeleteAsync(runUrl, ct);
        }
    }

    // value is what the API answered before per-car settings existed.
    [Fact]
    public async Task VehicleSettings_EmptyGiveTodaysValues_AndAPerCarValueReachesTheApi()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var settingsUrl = $"/api/vehicles/{DemoVin}/settings";
        var thresholdsUrl = $"/api/vehicles/{DemoVin}/tyre-pressure-thresholds";

        try
        {
            var before = await client.GetFromJsonAsync<JsonElement>(settingsUrl, ct);
            var listBefore = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
            var tyresBefore = await client.GetFromJsonAsync<TyrePressureThresholds>(thresholdsUrl, ct);

            Assert.Equal(JsonValueKind.Null, before.GetProperty("values").GetProperty("tyreLowBar").ValueKind);
            Assert.Equal(2.2, before.GetProperty("defaults").GetProperty("tyreLowBar").GetDouble());
            Assert.Equal("bev", before.GetProperty("defaults").GetProperty("vehicleType").GetString());
            Assert.Equal(JsonValueKind.Null, listBefore[0].GetProperty("hvBatteryCapacityKwh").ValueKind);
            Assert.Equal(JsonValueKind.Null, listBefore[0].GetProperty("vehicleTypeOverride").ValueKind);
            Assert.Equal(TyrePressureThresholds.Default, tyresBefore);

            var saved = await client.PatchAsJsonAsync(settingsUrl, new { tyreLowBar = 2.4, hvBatteryCapacityKwh = 51.0, vehicleType = "phev" }, ct);
            var listAfter = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
            var tyresAfter = await client.GetFromJsonAsync<TyrePressureThresholds>(thresholdsUrl, ct);
            var deployment = await client.GetFromJsonAsync<TyrePressureThresholds>("/api/vehicles/tyre-pressure-thresholds", ct);

            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            Assert.Equal(2.4, (await saved.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("values").GetProperty("tyreLowBar").GetDouble());
            Assert.Equal(51.0, listAfter[0].GetProperty("hvBatteryCapacityKwh").GetDouble());
            Assert.Equal("phev", listAfter[0].GetProperty("vehicleTypeOverride").GetString());
            Assert.Equal("bev", listAfter[0].GetProperty("vehicleType").GetString());
            Assert.Equal(TyrePressureThresholds.Default with { LowBar = 2.4 }, tyresAfter);
            Assert.Equal(TyrePressureThresholds.Default, deployment);

            // A field left out stays; a plain hybrid takes no battery size of its own.
            var hybrid = await client.PatchAsJsonAsync(settingsUrl, new { vehicleType = "hev" }, ct);
            var outOfRange = await client.PatchAsJsonAsync(settingsUrl, new { lowFuelPercent = 120 }, ct);
            var unknown = await client.PatchAsJsonAsync(settingsUrl, new { colour = "red" }, ct);
            var unknownCar = await client.GetAsync("/api/vehicles/FAKEVN00000000001/tyre-pressure-thresholds", ct);

            Assert.Equal(HttpStatusCode.BadRequest, hybrid.StatusCode);
            Assert.Equal(VehicleSettingsRules.BatteryOnHybridCode, await ProblemCodeAsync(hybrid, ct));
            Assert.Equal(VehicleSettingsRules.OutOfRangeCode, await ProblemCodeAsync(outOfRange, ct));
            Assert.Equal(VehicleSettingsEndpoints.UnknownFieldCode, await ProblemCodeAsync(unknown, ct));
            Assert.Equal(HttpStatusCode.NotFound, unknownCar.StatusCode);
        }
        finally
        {
            await client.PatchAsJsonAsync(settingsUrl, new { tyreLowBar = (double?)null, hvBatteryCapacityKwh = (double?)null, vehicleType = (string?)null }, ct);
        }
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

    // The report is built from the available capture, rather than a generated year of tyre readings.
    [Fact]
    public async Task TyreHistory_HasAMonthOfDays_AndTheTrendFindsTheLeakingTyre()
    {
        RequireTelemetryCapture();
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        using var history = System.Text.Json.JsonDocument.Parse(
            await client.GetStringAsync($"/api/vehicles/{DemoVin}/tyres?timeZone=Europe/Amsterdam", ct));

        Assert.Equal(30, history.RootElement.GetProperty("days").GetArrayLength());
        var trend = history.RootElement.GetProperty("trend");
        Assert.True(double.IsFinite(trend.GetProperty("rearRight").GetDouble()));
        Assert.True(double.IsFinite(trend.GetProperty("frontLeft").GetDouble()));
        Assert.Equal(14, history.RootElement.GetProperty("trendDays").GetInt32());
        Assert.DoesNotContain("rearRight", history.RootElement.GetProperty("losing").EnumerateArray().Select(p => p.GetString()));
        Assert.False(trend.TryGetProperty("own", out _));
    }

    // ── Log viewer ────────────────────────────────────────────────────────────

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

    // ── Data export ───────────────────────────────────────────────────────────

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
        foreach (var file in new[] { "vehicle.json", "trips.json", "maintenance.json", "climate-schedules.json", "commute-places.json", "telemetry.csv", "phone-trackers.json", "phone-positions.json" })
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

    // ── Diagnostics ───────────────────────────────────────────────────────────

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

    // ── Read-only API tokens ──────────────────────────────────────────────────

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

    // ── Rate limiting ─────────────────────────────────────────────────────────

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

    // ── Settings kept for the account ─────────────────────────────────────────

    // The demo database outlives each host, so every test saves values of its own rather than
    // counting on an account that has never saved anything.

    [Fact]
    public async Task Settings_FollowTheAccountToItsOtherDevices_KeyByKey()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var laptop = CreateClient(factory);
        using var phone = CreateClient(factory);
        await PasswordLoginAsync(laptop, ct);
        await PasswordLoginAsync(phone, ct);
        var theme = $"theme-{Guid.NewGuid():N}";
        var locale = $"locale-{Guid.NewGuid():N}";

        var laptopSave = await laptop.PatchAsJsonAsync("/api/settings/ui", new { theme }, ct);
        var phoneSave = await phone.PatchAsJsonAsync("/api/settings/ui", new { locale }, ct);

        Assert.Equal(HttpStatusCode.NoContent, laptopSave.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, phoneSave.StatusCode);
        // Each device saved one key, and neither save dropped the other's.
        Assert.Equal(theme, await SavedSettingAsync(laptop, "ui", "theme", ct));
        Assert.Equal(locale, await SavedSettingAsync(laptop, "ui", "locale", ct));
    }

    [Fact]
    public async Task Settings_OfAProviderAccount_StayApartFromAPasswordAccountOfTheSameName()
    {
        var ct = TestContext.Current.CancellationToken;
        using var idp = new FakeIdentityProvider { Subject = DemoUsername };
        await using var factory = CreateOidcFactory(idp, settings =>
        {
            settings["Auth__Username"] = DemoUsername;
            settings["Auth__Password"] = DemoPassword;
            settings["Auth__PasswordLoginEnabled"] = "true";
        });
        using var provider = CreateClient(factory);
        using var password = CreateClient(factory);
        await SignInAsync(provider, idp, "/", ct);
        await PasswordLoginAsync(password, ct);
        var theme = $"theme-{Guid.NewGuid():N}";

        var save = await provider.PatchAsJsonAsync("/api/settings/ui", new { theme }, ct);

        Assert.Equal(HttpStatusCode.NoContent, save.StatusCode);
        Assert.Equal(theme, await SavedSettingAsync(provider, "ui", "theme", ct));
        Assert.NotEqual(theme, await SavedSettingAsync(password, "ui", "theme", ct));
    }

    [Fact]
    public async Task Settings_RefuseVisitorsAndUnknownSections()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var visitor = CreateClient(factory);
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var anonymous = await visitor.GetAsync("/api/settings", ct);
        var unknown = await client.PatchAsJsonAsync("/api/settings/secrets", new { theme = "light" }, ct);
        var chargeHistory = await client.PatchAsJsonAsync("/api/settings/chargeHistory", new
        {
            defaultRatePerKwh = 0.25,
            manualSessionPrices = new Dictionary<string, decimal> { ["vehicle:session"] = 10m },
        }, ct);
        var notAnObject = await client.PatchAsJsonAsync("/api/settings/ui", new[] { "light" }, ct);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("settings.unknownSection", await ProblemCodeAsync(unknown, ct));
        Assert.Equal(HttpStatusCode.NoContent, chargeHistory.StatusCode);
        using var savedSettings = System.Text.Json.JsonDocument.Parse(
            await client.GetStringAsync("/api/settings", ct));
        var savedRate = savedSettings.RootElement
            .GetProperty("chargeHistory")
            .GetProperty("defaultRatePerKwh")
            .GetDouble();
        Assert.Equal(0.25, savedRate);
        Assert.Equal(HttpStatusCode.BadRequest, notAnObject.StatusCode);
        Assert.Equal("settings.notAnObject", await ProblemCodeAsync(notAnObject, ct));
    }

    [Fact]
    public async Task ClimateSchedules_RoundTripThroughTheApi()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        const string schedules = "/api/vehicles/DEMOVIN0000012345/climate-schedules";
        var request = new
        {
            name = (string?)null,
            enabled = true,
            startTime = "06:45",
            days = new[] { 6, 7 },
            timeZoneId = "Europe/Amsterdam",
            mode = "front",
            temperatureC = 21,
            rearDefroster = true,
            seatLeftLevel = 0,
            seatRightLevel = 0,
            onlyBelowC = 2.5,
            onlyAboveC = (double?)null,
        };

        var created = await client.PostAsJsonAsync(schedules, request, ct);
        using var body = System.Text.Json.JsonDocument.Parse(await created.Content.ReadAsStringAsync(ct));
        var schedule = body.RootElement;
        var id = schedule.GetProperty("id").GetInt32();
        var switchedOff = await client.PutAsJsonAsync($"{schedules}/{id}", request with { enabled = false }, ct);
        using var off = System.Text.Json.JsonDocument.Parse(await switchedOff.Content.ReadAsStringAsync(ct));
        var numericMode = await client.PostAsJsonAsync(schedules, new { request.startTime, request.timeZoneId, mode = 2, temperatureC = 21 }, ct);
        var deleted = await client.DeleteAsync($"{schedules}/{id}", ct);
        var deletedAgain = await client.DeleteAsync($"{schedules}/{id}", ct);

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Equal("front", schedule.GetProperty("mode").GetString());
        Assert.Equal("06:45", schedule.GetProperty("startTime").GetString());
        Assert.EndsWith("Z", schedule.GetProperty("nextRunUtc").GetString());
        Assert.Equal(HttpStatusCode.OK, switchedOff.StatusCode);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, off.RootElement.GetProperty("nextRunUtc").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, numericMode.StatusCode);
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deletedAgain.StatusCode);
    }

    // ── Trip routes ──────────────────────────────────────────────────────────

    // Through the whole stack, on the demo's trips: the editor answers for a saved trip, a route it
    // cannot take is refused with a problem code, a point the car never reported comes back placed
    // by hand in both formats, and a read-only token can read the editor but not save. The route is
    // reset at the end, since every host in this run shares the demo.
    [Fact]
    public async Task TripRoutes_CanBeEditedAndReset_ButNotWithAReadOnlyToken()
    {
        RequireTelemetryCapture();
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var trips = $"/api/vehicles/{DemoVin}/trips";
        var period = $"?from={DateTimeOffset.UtcNow.AddDays(-60):O}&to={DateTimeOffset.UtcNow:O}".Replace("+", "%2B", StringComparison.Ordinal);
        var timeline = await client.GetFromJsonAsync<List<TripDto>>($"{trips}{period}", ct) ?? [];
        var trip = timeline.FirstOrDefault(item => item.Id is not null && item.Points.Count >= 3);
        if (trip is null) throw SkipException.ForSkip("The telemetry capture has no editable trip in the selected period.");
        var id = trip.Id!.Value;
        var editor = (await client.GetFromJsonAsync<TripEditor>($"{trips}/{id}/editor", ct))!;
        var route = editor.Points
            .Select(point => new TripPointInput(new DateTimeOffset(point.RecordedAt), point.Latitude, point.Longitude))
            .ToList();
        route[0] = route[0] with { Latitude = route[0].Latitude + 0.0001 };

        try
        {
            var unknown = await client.GetAsync($"{trips}/{long.MaxValue}/editor", ct);
            var tooShort = await client.PutAsJsonAsync($"{trips}/{id}/points", new TripPointsRequest(route[..1]), ct);
            var saved = await client.PutAsJsonAsync($"{trips}/{id}/points", new TripPointsRequest(route), ct);
            var after = await saved.Content.ReadFromJsonAsync<TripEditor>(ct);
            var compact = (await client.GetFromJsonAsync<List<JsonElement>>($"{trips}{period}&format=compact", ct))!;

            var created = await client.PostAsJsonAsync("/api/tokens", new { name = "Routes" }, ct);
            var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
            using var bearer = CreateClient(factory, handleCookies: false);
            bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            var read = await bearer.GetAsync($"{trips}/{id}/editor", ct);
            var write = await bearer.PutAsJsonAsync($"{trips}/{id}/points", new TripPointsRequest(route), ct);
            var reset = await bearer.PostAsync($"{trips}/{id}/points/reset", null, ct);

            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);
            Assert.Equal("trip.pointCount", await ProblemCodeAsync(tooShort, ct));
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            Assert.Equal(TripPointSource.Manual, after!.Points[0].Source);
            Assert.Equal(editor.Points, after.OriginalPoints);
            var sources = compact.Single(t => t.GetProperty("id") is { ValueKind: JsonValueKind.Number } tripId && tripId.GetInt64() == id)
                .GetProperty("sources");
            Assert.Equal("manual", sources[0].GetString());
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
            Assert.Equal("token.readOnly", await ProblemCodeAsync(write, ct));
            Assert.Equal(HttpStatusCode.Forbidden, reset.StatusCode);
        }
        finally
        {
            var undone = await client.PostAsync($"{trips}/{id}/points/reset", null, ct);
            Assert.Null((await undone.Content.ReadFromJsonAsync<TripEditor>(ct))!.OriginalPoints);
        }
    }

    // ── RDW ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Dawarich_LinksAndBackfillRequireASessionAndAreDocumented()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var path = $"/api/vehicles/{DemoVin}/phone-trackers";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/dawarich/status", ct)).StatusCode);
        await PasswordLoginAsync(client, ct);
        var status = await client.GetFromJsonAsync<DawarichStatusResponse>("/api/dawarich/status", ct);
        Assert.Equal(new(true, "ok"), status);
        try
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(path, new { trackerIds = new[] { "" } }, ct)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(path, new { trackerIds = Array.Empty<string>() }, ct)).StatusCode);
            var trackers = (await client.GetFromJsonAsync<PhoneTrackersResponse>(path, ct))!;
            Assert.Empty(trackers.Linked);
            var configuredPath = Environment.GetEnvironmentVariable("DEMO_TELEMETRY_CSV");
            var capturePath = string.IsNullOrWhiteSpace(configuredPath)
                ? Path.Combine(RepositoryFiles.PathOf("telemetry"), "telemetry.csv")
                : configuredPath;
            if (File.Exists(capturePath))
                Assert.Empty(trackers.Available);
            else
                Assert.Equal("demo-phone", Assert.Single(trackers.Available).TrackerId);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{path}/backfill", new { from = DateTimeOffset.UtcNow.AddDays(1) }, ct)).StatusCode);
            var noTrackers = await client.PostAsJsonAsync($"{path}/backfill", new { from = DateTimeOffset.UtcNow.AddDays(-30) }, ct);
            Assert.Equal(HttpStatusCode.BadRequest, noTrackers.StatusCode);
            Assert.Equal("dawarich.notLinked", await ProblemCodeAsync(noTrackers, ct));
            var created = await client.PostAsJsonAsync("/api/tokens", new { name = "Phone read-only test" }, ct);
            var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
            using var bearer = CreateClient(factory, handleCookies: false);
            bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            Assert.Equal(HttpStatusCode.OK, (await bearer.GetAsync(path, ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await bearer.PutAsJsonAsync(path, new { trackerIds = Array.Empty<string>() }, ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await bearer.PostAsJsonAsync($"{path}/backfill", new { from = DateTimeOffset.UtcNow.AddDays(-30) }, ct)).StatusCode);
            var openApi = await client.GetFromJsonAsync<JsonElement>("/api/openapi/v1.json", ct);
            Assert.True(openApi.GetProperty("paths").TryGetProperty("/api/dawarich/status", out _));
            Assert.True(openApi.GetProperty("paths").TryGetProperty("/api/vehicles/{vin}/phone-trackers/backfill", out _));
        }
        finally
        {
            await client.PutAsJsonAsync(path, new { trackerIds = Array.Empty<string>() }, ct);
        }
    }

    // The installed app's positions: stored once however often a batch is sent, refused when
    // malformed, and only from a signed-in session, never a read-only token.
    [Fact]
    public async Task PhonePositions_AreStoredOnce_AndNeedASession()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var path = $"/api/vehicles/{DemoVin}/phone-positions";
        var now = DateTimeOffset.UtcNow;
        var batch = new
        {
            trackerId = "fake-device-0001",
            positions = new[]
            {
                new { recordedAt = now.AddMinutes(-2), latitude = 52.0, longitude = 5.0, accuracyM = 5.0, speedKmh = 40.0 },
                new { recordedAt = now.AddMinutes(-1), latitude = 52.005, longitude = 5.0, accuracyM = 5.0, speedKmh = 40.0 },
            },
        };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(path, batch, ct)).StatusCode);
        await PasswordLoginAsync(client, ct);

        var first = await client.PostAsJsonAsync(path, batch, ct);
        Assert.Equal(new(2), await first.Content.ReadFromJsonAsync<PhonePositionsStored>(ct));
        var again = await client.PostAsJsonAsync(path, batch, ct);
        Assert.Equal(new(0), await again.Content.ReadFromJsonAsync<PhonePositionsStored>(ct));

        var badTracker = await client.PostAsJsonAsync(path, batch with { trackerId = "x" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, badTracker.StatusCode);
        Assert.Equal("phone.invalidTracker", (await badTracker.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString());
        var badPosition = await client.PostAsJsonAsync(path, new
        {
            batch.trackerId,
            positions = new[] { new { recordedAt = now, latitude = 95.0, longitude = 5.0, accuracyM = 5.0, speedKmh = 40.0 } },
        }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, badPosition.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync("/api/vehicles/FAKEVN00000000009/phone-positions", batch, ct)).StatusCode);

        var created = await client.PostAsJsonAsync("/api/tokens", new { name = "Phone positions read-only test" }, ct);
        var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
        using var bearer = CreateClient(factory, handleCookies: false);
        bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.Forbidden, (await bearer.PostAsJsonAsync(path, batch, ct)).StatusCode);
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

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static async Task PasswordLoginAsync(HttpClient client, CancellationToken ct)
    {
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        login.EnsureSuccessStatusCode();
    }

    private static async Task<string?> SavedSettingAsync(HttpClient client, string section, string key, CancellationToken ct)
    {
        var sections = await client.GetFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>("/api/settings", ct);
        return sections!.TryGetValue(section, out var saved) && saved.TryGetProperty(key, out var value)
            ? value.GetString()
            : null;
    }

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response, CancellationToken ct)
    {
        using var problem = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return problem.RootElement.GetProperty("code").GetString();
    }

    /// <summary>
    /// Walks the whole sign-in: challenge, copy the nonce the handler generated into the fake
    /// provider so its id_token matches, then replay the provider's redirect back to the callback.
    /// </summary>
    private static async Task<HttpResponseMessage> SignInAsync(
        HttpClient client, FakeIdentityProvider idp, string returnUrl, CancellationToken ct)
    {
        var challenge = await client.GetAsync(
            $"/api/auth/oidc/login?returnUrl={Uri.EscapeDataString(returnUrl)}", ct);

        var authorizeQuery = QueryHelpers.ParseQuery(challenge.Headers.Location!.Query);
        idp.Nonce = authorizeQuery["nonce"];

        var callbackUrl = QueryHelpers.AddQueryString(OidcOptions.CallbackPath, new Dictionary<string, string?>
        {
            ["code"] = "test-auth-code",
            ["state"] = authorizeQuery["state"],
        });

        return await client.GetAsync(callbackUrl, ct);
    }

    private static string ExtractSessionCookie(HttpResponseMessage response)
    {
        var setCookie = response.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith($"{AuthEndpoints.CookieName}=", StringComparison.Ordinal));

        return setCookie[$"{AuthEndpoints.CookieName}=".Length..].Split(';')[0];
    }

    private static HttpClient CreateClient(WebApplicationFactory<ApiEntryPoint> factory, bool handleCookies = true) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = handleCookies,
        });

    private static TestApiFactory CreateOidcFactory(
        FakeIdentityProvider idp, Action<Dictionary<string, string?>>? configure = null)
    {
        var settings = BaseSettings();
        settings["Oidc__Authority"] = FakeIdentityProvider.IssuerUrl;
        settings["Oidc__ClientId"] = FakeIdentityProvider.ClientId;
        settings["Oidc__ClientSecret"] = FakeIdentityProvider.ClientSecret;
        configure?.Invoke(settings);

        return new TestApiFactory(settings, idp);
    }

    private static TestApiFactory CreatePasswordOnlyFactory(Action<Dictionary<string, string?>>? configure = null)
    {
        var settings = BaseSettings();
        settings["Auth__Username"] = DemoUsername;
        settings["Auth__Password"] = DemoPassword;
        configure?.Invoke(settings);

        return new TestApiFactory(settings, idp: null);
    }

    /// <summary>
    /// Keys are in environment-variable form ("__" for ":") because that is how the factory
    /// feeds them to the app; a null value clears the variable for the duration of the test.
    /// </summary>
    private static Dictionary<string, string?> BaseSettings()
    {
        var settings = BaseSettingsByKey();

        // The deployment's own names (AUTH_USERNAME, OIDC_AUTHORITY, ...) fill the same settings,
        // so one set in the developer's shell would change the behaviour under test as well.
        foreach (var variable in EnvironmentAliases.Map.Keys)
            settings[variable] = null;

        return settings;
    }

    private static Dictionary<string, string?> BaseSettingsByKey() => new()
    {
        ["ASPNETCORE_ENVIRONMENT"] = "Production",
        // A host starts for every test, and its startup warnings (localhost CORS, no trusted
        // proxies) are expected here, so only errors reach the test output. appsettings.json
        // lets Microsoft warnings through, so those namespaces are raised as well.
        ["Serilog__MinimumLevel__Default"] = "Error",
        ["Serilog__MinimumLevel__Override__Microsoft"] = "Error",
        ["Serilog__MinimumLevel__Override__Microsoft.AspNetCore"] = "Error",
        // No database, MQTT or SAIC gateway needed.
        ["DEMO_MODE"] = "true",
        // A test never asks GitHub for the latest release.
        ["UpdateCheck__Enabled"] = "false",
        // The test server speaks plain HTTP, so Secure cookies would never come back.
        ["Auth__CookieSecure"] = "false",
        ["Cors__Origins__0"] = "http://localhost",
        // Anything inherited from the developer's own environment would change the behaviour
        // under test.
        ["Oidc__Authority"] = null,
        ["Oidc__ClientId"] = null,
        ["Oidc__ClientSecret"] = null,
        ["Oidc__RedirectUri"] = null,
        ["Oidc__AllowedGroups"] = null,
        ["Oidc__AllowedEmails"] = null,
        ["Oidc__ProviderName"] = null,
        ["Oidc__AutoLogin"] = null,
        ["Auth__Username"] = null,
        ["Auth__Password"] = null,
        ["Auth__PasswordLoginEnabled"] = null,
        ["SAIC_USER"] = null,
        ["SAIC_PASSWORD"] = null,
    };

    private sealed class TestApiFactory(Dictionary<string, string?> environment, FakeIdentityProvider? idp)
        : WebApplicationFactory<ApiEntryPoint>
    {
        protected override IHost CreateHost(IHostBuilder builder)
        {
            // WebApplicationFactory's configuration hooks only run once the host is being built,
            // but Program.cs reads DEMO_MODE and the connection string while it is still
            // assembling the builder. Environment variables are the only input in place that
            // early, so they are applied for the duration of host construction and restored
            // immediately after -- by then the configuration has been read into the host.
            var previous = environment.Keys.ToDictionary(key => key, Environment.GetEnvironmentVariable);

            foreach (var (key, value) in environment)
                Environment.SetEnvironmentVariable(key, value);

            try
            {
                return base.CreateHost(builder);
            }
            finally
            {
                foreach (var (key, value) in previous)
                    Environment.SetEnvironmentVariable(key, value);
            }
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // WebApplicationFactory defaults the host to Development, which would switch off the
            // CSRF origin check and relax CORS -- not the pipeline these tests are about.
            builder.UseEnvironment("Production");

            if (idp is null)
                return;

            builder.ConfigureTestServices(services =>
                // Runs before the framework's own post-configure step, which is what turns a
                // preset Configuration into a static configuration manager (no discovery call)
                // and wraps the handler into the backchannel HttpClient.
                services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, options =>
                {
                    options.Configuration = idp.Configuration;
                    options.BackchannelHttpHandler = idp.CreateBackchannel();
                }));
        }
    }
}
