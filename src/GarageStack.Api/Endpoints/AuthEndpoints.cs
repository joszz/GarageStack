using GarageStack.Api.Authentication;
using GarageStack.Api.Security;
using GarageStack.Core.Helpers;
using GarageStack.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Caching.Memory;

namespace GarageStack.Api.Endpoints;

public static class AuthEndpoints
{
    public const string CookieName = "garagestack-auth";

    private static readonly TimeSpan PasswordSessionLifetime = TimeSpan.FromHours(12);
    private static readonly TimeSpan PasswordRememberMeLifetime = TimeSpan.FromDays(30);

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        // Resolved once here instead of taken as handler parameters: both are fixed at startup
        // from configuration. Static analysis (CodeQL) treats every handler parameter as request
        // input, which would turn each check on these settings into a false alarm.
        var oidc = app.ServiceProvider.GetRequiredService<OidcOptions>();
        var passwordLogin = app.ServiceProvider.GetRequiredService<PasswordLoginOptions>();
        var clock = app.ServiceProvider.GetRequiredService<TimeProvider>();
        var logger = app.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger(AuthenticationSetup.LogCategory);
        var notices = AuthNotices.For(oidc, passwordLogin).Select(n => n.Code).ToArray();

        var group = app.MapGroup("/api/auth")
            .WithTags("Authentication");

        // Public on purpose: the login page has to know which sign-in methods exist before
        // anyone is authenticated. It exposes no secrets, only which buttons to render.
        group.MapGet("/config", () =>
            Results.Ok(new AuthConfigResponse(
                PasswordLoginEnabled: passwordLogin.Enabled,
                OidcEnabled: oidc.Enabled,
                OidcProviderName: oidc.Enabled ? oidc.ProviderName : null,
                OidcAutoLogin: oidc.Enabled && oidc.AutoLogin)))
        .Produces<AuthConfigResponse>()
        .WithSummary("Get the enabled sign-in methods");

        // A browser navigation, not a fetch: the response is a redirect to the identity
        // provider, and the provider redirects back to OidcOptions.CallbackPath.
        group.MapGet("/oidc/login", async (string? returnUrl, HttpContext httpContext) =>
        {
            if (!oidc.Enabled)
                return Results.NotFound();

            var properties = new AuthenticationProperties { RedirectUri = LocalRedirect.Sanitize(returnUrl) };

            try
            {
                await httpContext.ChallengeAsync(OpenIdConnectDefaults.AuthenticationScheme, properties);
                return Results.Empty;
            }
            catch (Exception ex) when (!httpContext.Response.HasStarted)
            {
                // The challenge talks to the provider before it redirects anywhere (fetching the
                // discovery document, and pushing the authorization request when the provider
                // supports PAR), so bad client credentials or an unreachable provider surface
                // here. This is a browser navigation: answer with the login page carrying an
                // error, not a JSON 500 the user can do nothing with.
                logger.LogError(ex, "Could not start OIDC sign-in with {Authority}", oidc.Authority);

                return Results.Redirect(AuthenticationSetup.LoginPageUrl("oidc_failed"));
            }
        })
        .RequireRateLimiting("oidc-login")
        .Produces(StatusCodes.Status302Found)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Start the OpenID Connect sign-in flow: a browser navigation, redirected to the provider (404 without one)");

        group.MapPost("/logout", async (HttpContext httpContext, AppDbContext db, IMemoryCache cache, CancellationToken ct) =>
        {
            // Revoke the session server-side so a cookie copied before logout (from a
            // compromised device, say) stops working immediately instead of at its own expiry.
            // Authentication is not required: with no session there is simply nothing to revoke.
            var result = await httpContext.AuthenticateAsync();
            var sessionId = result.Principal?.FindFirst(SessionPrincipal.SessionIdClaimType)?.Value;

            if (!string.IsNullOrEmpty(sessionId))
            {
                var expiresAtUtc = result.Properties?.ExpiresUtc?.UtcDateTime
                    ?? clock.GetUtcNow().UtcDateTime.Add(PasswordRememberMeLifetime);
                await TokenRevocation.RevokeAsync(db, cache, sessionId, expiresAtUtc, clock.GetUtcNow().UtcDateTime, ct);
            }

            await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .WithSummary("Clear the session cookie and revoke the session server-side");

        group.MapGet("/me", async (HttpContext httpContext) =>
        {
            var result = await httpContext.AuthenticateAsync();
            if (!result.Succeeded || result.Principal is null)
                return Results.Unauthorized();

            var username = SessionPrincipal.ResolveDisplayName(result.Principal);
            var method = SignInMethodOf(result.Principal);
            return Results.Ok(new MeResponse(
                username,
                result.Properties?.ExpiresUtc?.UtcDateTime,
                method,
                method == SignInMethods.Oidc ? oidc.ProviderName : null,
                notices));
        })
        .RequireAuthorization()
        .Produces<MeResponse>()
        .WithSummary("Get the signed-in account: its name, how it signed in, when the session ends, and any warnings about how sign-in is set up");

        // Raises the account's session generation, which every other session cookie of the account
        // falls behind, and signs this session in again under the new one. API tokens and calendar
        // feeds are not sessions and keep working: they are revoked one by one in Settings.
        group.MapPost("/sessions/sign-out-others", async (HttpContext httpContext, AppDbContext db, IMemoryCache cache, CancellationToken ct) =>
        {
            var result = await httpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            if (!result.Succeeded || result.Principal is not { } principal)
                return Results.Unauthorized();

            var method = principal.Identity?.AuthenticationType;
            if (SessionPrincipal.ResolveAccountKey(principal) is not { } account || method is null)
                return ApiProblems.Problem(StatusCodes.Status403Forbidden, "auth.noAccount",
                    "This session names no account to sign out");

            var generation = await SessionGenerations.RaiseAsync(db, cache, account, clock.GetUtcNow().UtcDateTime, ct);

            var renewed = SessionPrincipal.Create(
                SessionPrincipal.ResolveDisplayName(principal),
                SessionPrincipal.ResolveSubject(principal),
                method,
                principal.FindFirst(SessionPrincipal.SessionIdClaimType)?.Value ?? SessionPrincipal.NewSessionId(),
                generation);

            // The same end as before: the page keeps the expiry it was told about at sign-in.
            await httpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                renewed,
                new AuthenticationProperties { IsPersistent = true, ExpiresUtc = result.Properties?.ExpiresUtc });

            logger.LogInformation(
                "Signed out the other devices of {User}", LogRedaction.Account(SessionPrincipal.ResolveDisplayName(principal)));

            return Results.NoContent();
        })
        .RequireAuthorization()
        .RequireRateLimiting("login")
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .WithSummary("Sign out every other session of this account, keeping this one (403 auth.noAccount for a session that names no account)");

        group.MapPost("/login", async (LoginRequest req, HttpContext httpContext) =>
        {
            if (!passwordLogin.Enabled)
            {
                logger.LogWarning(
                    "Password login attempt while disabled (configured: {Configured})", passwordLogin.Configured);
                return Results.NotFound();
            }

            var providedUsername = req.Username?.Trim() ?? string.Empty;
            var providedPassword = req.Password ?? string.Empty;

            var validUser = SecretComparer.FixedTimeEquals(providedUsername, passwordLogin.Username);
            var validPassword = SecretComparer.FixedTimeEquals(providedPassword, passwordLogin.Password);

            if (!validUser || !validPassword)
            {
                // The attempted username is deliberately not logged: with the MG account fallback
                // it is usually an email address, and a typo'd password would put it in the
                // 30-day log files.
                logger.LogWarning(
                    "Failed login attempt from IP={RemoteIp}", httpContext.Connection.RemoteIpAddress);
                return Results.Unauthorized();
            }

            var expires = clock.GetUtcNow().Add(
                req.RememberMe ? PasswordRememberMeLifetime : PasswordSessionLifetime);

            var principal = SessionPrincipal.Create(
                providedUsername,
                providedUsername,
                CookieAuthenticationDefaults.AuthenticationScheme,
                SessionPrincipal.NewSessionId(),
                await AuthenticationSetup.GenerationForSignInAsync(
                    httpContext, CookieAuthenticationDefaults.AuthenticationScheme, providedUsername));

            await httpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties { IsPersistent = true, ExpiresUtc = expires });

            return Results.Ok(new LoginResponse(providedUsername, expires.UtcDateTime));
        })
        .RequireRateLimiting("login")
        .Produces<LoginResponse>()
        .Produces(StatusCodes.Status401Unauthorized)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Authenticate with the built-in password login, which sets the session cookie (404 while it is switched off)");

        return app;
    }

    private static string SignInMethodOf(System.Security.Claims.ClaimsPrincipal principal) =>
        principal.Identity?.AuthenticationType switch
        {
            OpenIdConnectDefaults.AuthenticationScheme => SignInMethods.Oidc,
            ApiTokenAuthentication.Scheme => SignInMethods.Token,
            _ => SignInMethods.Password,
        };
}

/// <summary>How a session signed in, as <see cref="MeResponse.SignInMethod"/> names it.</summary>
public static class SignInMethods
{
    public const string Password = "password";
    public const string Oidc = "oidc";
    public const string Token = "token";
}

public sealed record LoginRequest(string Username, string Password, bool RememberMe = false);
public sealed record LoginResponse(string Username, DateTime ExpiresAtUtc);

/// <param name="Username">The name to show: from the password login, or the provider's most readable claim.</param>
/// <param name="ExpiresAtUtc">When the session ends; the session cannot be renewed, so this is when the next sign-in is due.</param>
/// <param name="SignInMethod">"password", "oidc" or, for a request made with an API token, "token".</param>
/// <param name="ProviderName">The identity provider's name, for an OIDC session only.</param>
/// <param name="Notices">Codes for weaknesses in how sign-in is set up: sharedMgPassword, oidcOpenAccess, passwordLoginAlongsideOidc.</param>
public sealed record MeResponse(
    string Username,
    DateTime? ExpiresAtUtc,
    string SignInMethod,
    string? ProviderName,
    IReadOnlyList<string> Notices);
public sealed record AuthConfigResponse(
    bool PasswordLoginEnabled,
    bool OidcEnabled,
    string? OidcProviderName,
    bool OidcAutoLogin);
