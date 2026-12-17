using GarageStack.Api;
using GarageStack.Api.Authentication;
using GarageStack.Api.Endpoints;
using GarageStack.Core.Configuration;
using GarageStack.Data;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.AspNetCore;

namespace GarageStack.Tests;

/// <summary>
/// The base of every test that starts the real API host in demo mode: the factory that starts
/// it, and the helpers to sign in and read its answers. No database, MQTT broker or SAIC gateway
/// is needed.
///
/// xUnit runs test classes in parallel and the tests inside one class one after another, so the
/// host tests are split over several classes by topic. Each host gets a demo database of its own,
/// which is what lets them start side by side; keep a class to a few seconds of tests, or the
/// whole run waits on it.
/// </summary>
public abstract class ApiHostTests
{
    private protected const string DemoUsername = "demo";
    private protected const string DemoPassword = "demo-password";
    private protected const string DemoVin = "DEMOVIN0000012345";

    private protected static async Task PasswordLoginAsync(HttpClient client, CancellationToken ct)
    {
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        login.EnsureSuccessStatusCode();
    }

    private protected static async Task<string?> SavedSettingAsync(HttpClient client, string section, string key, CancellationToken ct)
    {
        var sections = await client.GetFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>("/api/settings", ct);
        return sections!.TryGetValue(section, out var saved) && saved.TryGetProperty(key, out var value)
            ? value.GetString()
            : null;
    }

    private protected static async Task<string?> ProblemCodeAsync(HttpResponseMessage response, CancellationToken ct)
    {
        using var problem = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return problem.RootElement.GetProperty("code").GetString();
    }

    /// <summary>
    /// Walks the whole sign-in: challenge, copy the nonce the handler generated into the fake
    /// provider so its id_token matches, then replay the provider's redirect back to the callback.
    /// </summary>
    private protected static async Task<HttpResponseMessage> SignInAsync(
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

    private protected static string ExtractSessionCookie(HttpResponseMessage response)
    {
        var setCookie = response.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith($"{AuthEndpoints.CookieName}=", StringComparison.Ordinal));

        return setCookie[$"{AuthEndpoints.CookieName}=".Length..].Split(';')[0];
    }

    private protected static HttpClient CreateClient(WebApplicationFactory<ApiEntryPoint> factory, bool handleCookies = true) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = handleCookies,
        });

    private protected static TestApiFactory CreateOidcFactory(
        FakeIdentityProvider idp, Action<Dictionary<string, string?>>? configure = null)
    {
        var settings = BaseSettings();
        settings["Oidc__Authority"] = FakeIdentityProvider.IssuerUrl;
        settings["Oidc__ClientId"] = FakeIdentityProvider.ClientId;
        settings["Oidc__ClientSecret"] = FakeIdentityProvider.ClientSecret;
        configure?.Invoke(settings);

        return new TestApiFactory(settings, idp);
    }

    private protected static TestApiFactory CreatePasswordOnlyFactory(Action<Dictionary<string, string?>>? configure = null)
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
    private protected static Dictionary<string, string?> BaseSettings()
    {
        var settings = BaseSettingsByKey();

        // The deployment's own names (AUTH_USERNAME, OIDC_AUTHORITY, ...) fill the same settings,
        // so one set in the developer's shell would change the behaviour under test as well.
        foreach (var variable in EnvironmentAliases.Map.Keys)
            settings[variable] = null;

        return settings;
    }

    private protected static Dictionary<string, string?> BaseSettingsByKey() => new()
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

    private protected sealed class TestApiFactory(Dictionary<string, string?> environment, FakeIdentityProvider? idp)
        : WebApplicationFactory<ApiEntryPoint>
    {
        // The process environment is one for every host in the test run, so one host at a time
        // holds it: from setting its variables until Program.cs has read its configuration.
        // Building the host, seeding the demo and starting it happen after that, side by side.
        private static readonly SemaphoreSlim EnvironmentGate = new(1, 1);

        // The demo registers its database by name, and EF shares a named in-memory database
        // between every host in the process. A root of its own gives each host a fresh one.
        private readonly InMemoryDatabaseRoot _database = new();

        // The variables as they were before this host set its own; null once given back.
        private Dictionary<string, string?>? _previous;

        protected override IHost CreateHost(IHostBuilder builder)
        {
            // WebApplicationFactory's configuration hooks only run once the host is being built,
            // but Program.cs reads DEMO_MODE and the connection string while it is still
            // assembling the builder. Environment variables are the only input in place that
            // early, so they are set here and given back from the test services below, which
            // Program.cs's builder.Build() applies: by then the configuration has been read.
            EnvironmentGate.Wait();
            _previous = environment.Keys.ToDictionary(key => key, Environment.GetEnvironmentVariable);

            foreach (var (key, value) in environment)
                Environment.SetEnvironmentVariable(key, value);

            try
            {
                return base.CreateHost(builder);
            }
            finally
            {
                // A startup that failed before Program.cs built its host still gives them back.
                RestoreEnvironment();
            }
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // WebApplicationFactory defaults the host to Development, which would switch off the
            // CSRF origin check and relax CORS -- not the pipeline these tests are about.
            builder.UseEnvironment("Production");

            // ConfigureWebHost itself runs before CreateHost; this callback only once Program.cs
            // builds its host, on Program.cs's own thread.
            builder.ConfigureTestServices(services =>
            {
                RestoreEnvironment();

                services.ConfigureDbContext<AppDbContext>(options =>
                    options.UseInMemoryDatabase("garagestack-demo", _database));

                // Program.cs's logger takes over Serilog's static one, which Program.cs replaces
                // twice while it starts. Hosts starting side by side would take over each other's,
                // so a test host logs through one of its own: errors only, to the console. The
                // request log would fall back to the static one, so it is given this one too.
                services.AddSerilog(
                    (_, logger) => logger.MinimumLevel.Error().WriteTo.Console(),
                    preserveStaticLogger: true);
                services.AddOptions<RequestLoggingOptions>()
                    .Configure<Serilog.ILogger>((options, logger) => options.Logger = logger);

                if (idp is null)
                    return;

                // Runs before the framework's own post-configure step, which is what turns a
                // preset Configuration into a static configuration manager (no discovery call)
                // and wraps the handler into the backchannel HttpClient.
                services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, options =>
                {
                    options.Configuration = idp.Configuration;
                    options.BackchannelHttpHandler = idp.CreateBackchannel();
                });
            });
        }

        // Called from the test services and from CreateHost, on two threads: only the first call
        // gives the variables back and opens the gate.
        private void RestoreEnvironment()
        {
            var previous = Interlocked.Exchange(ref _previous, null);
            if (previous is null)
                return;

            foreach (var (key, value) in previous)
                Environment.SetEnvironmentVariable(key, value);

            EnvironmentGate.Release();
        }
    }
}
