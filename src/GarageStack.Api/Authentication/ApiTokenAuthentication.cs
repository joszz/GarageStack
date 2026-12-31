using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using GarageStack.Api.Endpoints;
using GarageStack.Api.Mcp;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace GarageStack.Api.Authentication;

/// <summary>
/// API tokens: "Authorization: Bearer gs_..." reads GarageStack's data as the account that made the
/// token, without a session. A token reads and nothing more: it is refused for any request that
/// changes something, for managing tokens, and for the full export and the server logs. The one
/// exception is a token made to send commands (<see cref="ApiTokenScope.Commands"/>), which may
/// also call the endpoint marked with <see cref="TakesCommandTokens"/>.
/// </summary>
internal static class ApiTokenAuthentication
{
    public const string Scheme = "ApiToken";

    /// <summary>Picks the token scheme for a request that carries a GarageStack token, the session cookie otherwise.</summary>
    public const string SessionOrTokenScheme = "SessionOrApiToken";

    private const string TokenPrefix = "gs_";
    private const string BearerPrefix = "Bearer ";
    private const string ScopeClaimType = "garagestack:token-scope";
    private const string PrefixClaimType = "garagestack:token-prefix";

    // Last use is kept to the minute, so a script polling every few seconds is not a write each time.
    private static readonly TimeSpan UsageResolution = TimeSpan.FromMinutes(1);

    // Reads a token must not do either: the export is every trip and every position the car ever
    // reported, and the logs and the diagnostics are the services' own. A leaked token meant for a
    // dashboard sensor would otherwise hand over the whole history. A webhook's address often holds a
    // key of the service it belongs to.
    private static readonly string[] SessionOnlyReads = [ExportEndpoints.Path, LogEndpoints.Path, DiagnosticsEndpoints.Path, WebhookEndpoints.Path];

    /// <summary>
    /// Whether the request carries a GarageStack token. Only "Bearer gs_..." counts: a proxy in front
    /// that passes its own bearer token (oauth2-proxy and similar forward-auth setups) must not push
    /// a request that also has a valid session cookie onto the token scheme, where it would fail.
    /// </summary>
    public static bool HasBearerToken(HttpRequest request) =>
        request.Headers.Authorization.ToString().StartsWith(BearerPrefix + TokenPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Marks the endpoint a token of <see cref="ApiTokenScope.Commands"/> may POST to.</summary>
    internal sealed class TakesCommandTokens;

    /// <summary>Whether the request is signed in with a token rather than a session.</summary>
    public static bool IsToken(ClaimsPrincipal user) =>
        user.Identity is { IsAuthenticated: true, AuthenticationType: Scheme };

    /// <summary>
    /// The token a request came with, for a log line: its name and how it starts, so the line can
    /// be matched to one in the settings even when two share a name.
    /// </summary>
    public static string LogName(ClaimsPrincipal user) =>
        $"API token {LogRedaction.Account(user.Identity?.Name)} ({user.FindFirstValue(PrefixClaimType)})";

    /// <summary>A new token, and what is kept of it: its hash and its first characters.</summary>
    public static (string Token, string Hash, string Prefix) Create()
    {
        var token = TokenPrefix + Base64UrlTextEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        return (token, Hash(token), token[..ApiTokenLimits.PrefixLength]);
    }

    /// <summary>Whether a use at <paramref name="now"/> is worth a write: last use is kept to the minute.</summary>
    public static bool IsUseWorthNoting(ApiToken token, DateTime now) =>
        token.LastUsedAt is not { } lastUsed || now - lastUsed >= UsageResolution;

    public static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>
    /// Why a request signed in with a token is refused, or null when a token may make it: only a
    /// GET (or HEAD), and never one to the token endpoints, the export, the logs, the
    /// diagnostics or the webhooks. The middleware enforces it, and the API reference reads it to say which
    /// endpoints a token can call.
    /// The one POST a token may make is to the MCP server: its protocol sends every call as a POST,
    /// and what keeps it to reading is the tool set, which holds read-only tools only
    /// (McpToolsTests pins the list).
    /// </summary>
    public static ValidationError? Refusal(string method, PathString path) =>
        HttpMethods.IsPost(method) && path.Equals(McpSetup.Path, StringComparison.OrdinalIgnoreCase)
            ? null
            : !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method)
            ? ReadOnly
            : path.StartsWithSegments(ApiTokenEndpoints.Path) || path.StartsWithSegments(CalendarEndpoints.LinkPath)
                ? new("token.cannotManageTokens", "API tokens are managed from a signed-in session only")
                : SessionOnlyReads.Any(p => path.StartsWithSegments(p))
                    ? new("token.sessionOnly", "The export, the logs, the diagnostics and the webhooks need a signed-in session; an API token cannot read them")
                    : null;

    internal sealed class Handler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IApiTokenRepository tokens) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var header = Request.Headers.Authorization.ToString();
            if (!header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();

            var presented = header[BearerPrefix.Length..].Trim();
            if (!presented.StartsWith(TokenPrefix, StringComparison.Ordinal))
                return AuthenticateResult.Fail("Not a GarageStack API token");

            var token = await tokens.FindByHashAsync(Hash(presented), Context.RequestAborted);
            if (token is null) return AuthenticateResult.Fail("Unknown or revoked API token");
            // A calendar feed's token opens the feed, through its address, and nothing else.
            if (token.Scope is not (ApiTokenScope.Read or ApiTokenScope.Commands))
                return AuthenticateResult.Fail("This token only opens the calendar feed");

            var now = TimeProvider.GetUtcNow().UtcDateTime;
            if (token.ExpiresAt <= now) return AuthenticateResult.Fail("This API token has expired");
            if (IsUseWorthNoting(token, now))
                await MarkUsedAsync(token.Id, now);

            var identity = new ClaimsIdentity(
                [
                    new Claim(SessionPrincipal.AccountKeyClaimType, token.AccountKey),
                    new Claim(ClaimTypes.Name, token.Name),
                    new Claim(ScopeClaimType, token.Scope.ToString()),
                    new Claim(PrefixClaimType, token.Prefix),
                ],
                Scheme.Name);
            return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
        }

        // Last use is a convenience shown in the token list. A database hiccup while noting it must
        // not turn the read the token was sent for into a 500.
        private async Task MarkUsedAsync(int id, DateTime now)
        {
            try
            {
                await tokens.MarkUsedAsync(id, now, Context.RequestAborted);
            }
            catch (Exception ex) when (!Context.RequestAborted.IsCancellationRequested)
            {
                Logger.LogWarning(ex, "Could not note the last use of API token {TokenId}", id);
            }
        }
    }

    /// <summary>
    /// Holds a token to reading: a request signed in with one may only GET, and never reach the
    /// token endpoints, the export, the logs, the diagnostics or the webhooks, so a leaked token cannot send
    /// commands, change settings, make more tokens or carry off the car's whole history. A token
    /// made for it may send commands besides, while the deployment allows that.
    /// </summary>
    internal sealed class ReadOnlyMiddleware(RequestDelegate next, ApiTokenOptions options)
    {
        public async Task InvokeAsync(HttpContext context)
        {
            if (IsToken(context.User) && RefusalFor(context) is { } refusal)
            {
                await ApiProblems.Problem(StatusCodes.Status403Forbidden, refusal.Code, refusal.Message)
                    .ExecuteAsync(context);
                return;
            }

            await next(context);
        }

        private ValidationError? RefusalFor(HttpContext context)
        {
            var refusal = Refusal(context.Request.Method, context.Request.Path);
            if (refusal is null || !context.User.HasClaim(ScopeClaimType, nameof(ApiTokenScope.Commands))) return refusal;
            if (context.GetEndpoint()?.Metadata.GetMetadata<TakesCommandTokens>() is not null)
                return options.CommandsEnabled ? null : CommandsOff;
            return refusal == ReadOnly ? CommandsOnly : refusal;
        }
    }

    /// <summary>What a token is told that would change something it may not.</summary>
    private static readonly ValidationError ReadOnly =
        new("token.readOnly", "An API token can only read; sign in to change anything");

    private static readonly ValidationError CommandsOnly =
        new("token.commandsOnly", "This API token can read and send commands; sign in to change anything else");

    /// <summary>The deployment does not let tokens send commands, or no longer does.</summary>
    public static readonly ValidationError CommandsOff =
        new("token.commandsOff", "API tokens cannot send commands here; API_TOKEN_COMMANDS_ENABLED switches that on");

    /// <summary>No token opens the car, whatever it was made for.</summary>
    public static readonly ValidationError CannotOpen =
        new("token.cannotOpen", "An API token cannot unlock the car or open its boot; sign in to do that");
}
