using System.Net;
using GarageStack.Api.Authentication;
using GarageStack.Api.Endpoints;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace GarageStack.Tests;

/// <summary>
/// Signing in through an OpenID Connect provider, against <see cref="FakeIdentityProvider"/>:
/// the challenge, the provider round-trip, code redemption over the backchannel, claim mapping
/// and group restrictions, and how password login sits beside a provider.
/// </summary>
public sealed class OidcSignInTests : ApiHostTests
{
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
}
