using System.Net;
using System.Text.Json;
using GarageStack.Api.Endpoints;

namespace GarageStack.Tests;

/// <summary>
/// The account's sessions and settings: password login when no provider is configured, the
/// session cookie and its revocation, and the settings that follow the account.
/// </summary>
public sealed class AccountSessionTests : ApiHostTests
{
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
        var notAnObject = await client.PatchAsJsonAsync("/api/settings/ui", new[] { "light" }, ct);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("settings.unknownSection", await ProblemCodeAsync(unknown, ct));
        Assert.Equal(HttpStatusCode.BadRequest, notAnObject.StatusCode);
        Assert.Equal("settings.notAnObject", await ProblemCodeAsync(notAnObject, ct));
    }
}
