using GarageStack.Api.Authentication;
using GarageStack.Api.Reference;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// The signed-in account's API tokens. A token is shown once, when it is made; after
/// that only its name and first characters are. Tokens themselves cannot use these endpoints.
/// </summary>
public static class ApiTokenEndpoints
{
    internal const string Path = "/api/tokens";

    public static IEndpointRouteBuilder MapApiTokenEndpoints(this IEndpointRouteBuilder app)
    {
        // Deployment configuration, not request input.
        var apiReference = app.ServiceProvider.GetRequiredService<ApiReferenceOptions>();
        var options = app.ServiceProvider.GetRequiredService<ApiTokenOptions>();

        var group = app.MapGroup(Path)
            .WithTags("API tokens")
            .RequireAuthorization()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/", async (HttpContext httpContext, IApiTokenRepository tokens, CancellationToken ct) =>
        {
            if (SessionPrincipal.ResolveAccountKey(httpContext.User) is not { } account) return NoAccount();
            // The calendar feed's token is managed with the feed, not listed here.
            var list = await tokens.ListAsync(account, [ApiTokenScope.Read, ApiTokenScope.Commands], ct);
            return Results.Ok(list.Select(ToDto));
        })
        .Produces<ApiTokenDto[]>()
        .WithSummary("List the signed-in account's API tokens, newest first, without the tokens themselves");

        group.MapPost("/", async (
            HttpContext httpContext, CreateApiTokenRequest req, IApiTokenRepository tokens, TimeProvider clock, CancellationToken ct) =>
        {
            if (SessionPrincipal.ResolveAccountKey(httpContext.User) is not { } account) return NoAccount();

            var name = req.Name?.Trim() ?? "";
            if (name.Length == 0)
                return ApiProblems.BadRequest("token.nameRequired", "Give the token a name, to know it by later");
            if (name.Length > ApiTokenLimits.NameMaxLength)
                return ApiProblems.BadRequest("token.nameTooLong", $"Name must be {ApiTokenLimits.NameMaxLength} characters or fewer");
            if (ScopeOf(req.Scope) is not { } scope)
                return ApiProblems.BadRequest("token.scopeInvalid", $"scope must be '{ReadScope}' or '{CommandsScope}'");
            if (scope == ApiTokenScope.Commands && !options.CommandsEnabled)
                return ApiProblems.BadRequest(ApiTokenAuthentication.CommandsOff);
            if (scope == ApiTokenScope.Commands && req.ExpiresInDays is null)
                return ApiProblems.BadRequest("token.expiryRequired", "A token that sends commands needs an end: give expiresInDays");
            if (req.ExpiresInDays is < 1 or > ApiTokenLimits.MaxLifetimeDays)
                return ApiProblems.BadRequest("token.expiryInvalid", $"expiresInDays must be between 1 and {ApiTokenLimits.MaxLifetimeDays}");
            if (await tokens.CountAsync(account, ct) >= ApiTokenLimits.MaxPerAccount)
                return ApiProblems.BadRequest("token.tooMany", $"An account can have {ApiTokenLimits.MaxPerAccount} tokens; revoke one first");

            var (token, hash, prefix) = ApiTokenAuthentication.Create();
            var saved = await tokens.AddAsync(new ApiToken
            {
                AccountKey = account,
                Name = name,
                TokenHash = hash,
                Prefix = prefix,
                Scope = scope,
                ExpiresAt = req.ExpiresInDays is { } days ? clock.GetUtcNow().UtcDateTime.AddDays(days) : null,
            }, ct);
            return Results.Ok(new CreatedApiTokenDto(ToDto(saved), token));
        })
        .Produces<CreatedApiTokenDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Make an API token, to read or to send commands as well; the response is the only time the token is shown");

        group.MapDelete("/{id:int}", async (HttpContext httpContext, int id, IApiTokenRepository tokens, CancellationToken ct) =>
        {
            if (SessionPrincipal.ResolveAccountKey(httpContext.User) is not { } account) return NoAccount();
            return await tokens.DeleteAsync(account, id, ct) ? Results.NoContent() : Results.NotFound();
        })
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Revoke an API token: it stops working at once");

        // The settings link to the reference page, and offer a token that sends commands, only
        // where the deployment has them.
        group.MapGet("/options", () => Results.Ok(new ApiTokenOptionsDto(apiReference.Enabled, options.CommandsEnabled)))
            .Produces<ApiTokenOptionsDto>()
            .WithSummary("What this deployment offers besides reading: the API reference page (API_REFERENCE_ENABLED) and tokens that send commands (API_TOKEN_COMMANDS_ENABLED)");

        return app;
    }

    private static ApiTokenDto ToDto(ApiToken t) => new(
        t.Id, t.Name, t.Prefix, t.CreatedAt, t.LastUsedAt,
        t.Scope == ApiTokenScope.Commands ? CommandsScope : ReadScope, t.ExpiresAt);

    private const string ReadScope = "read";
    private const string CommandsScope = "commands";

    private static ApiTokenScope? ScopeOf(string? text) => text switch
    {
        null or ReadScope => ApiTokenScope.Read,
        CommandsScope => ApiTokenScope.Commands,
        _ => null,
    };

    private static IResult NoAccount() =>
        ApiProblems.Problem(StatusCodes.Status403Forbidden, "token.noAccount",
            "This session names no account to make tokens for");
}

/// <param name="Name">What to call it, to know it by later.</param>
/// <param name="Scope">"read" (when left out), or "commands" for one that sends commands as well.</param>
/// <param name="ExpiresInDays">After how many days it stops working, at most 365. "commands" needs one.</param>
public record CreateApiTokenRequest(string? Name, string? Scope = null, int? ExpiresInDays = null);

/// <summary>A token as the list shows it, without the token itself.</summary>
/// <param name="Id">What to revoke it by.</param>
/// <param name="Name">What its maker called it.</param>
/// <param name="Prefix">Its first characters.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="LastUsedAt">When it was last used, to the minute.</param>
/// <param name="Scope">"read", or "commands" for one that sends commands as well.</param>
/// <param name="ExpiresAt">When it stops working, or null for one that works until revoked.</param>
public record ApiTokenDto(
    int Id, string Name, string Prefix, DateTime CreatedAt, DateTime? LastUsedAt, string Scope, DateTime? ExpiresAt);

/// <summary>What the token settings offer in this deployment.</summary>
/// <param name="ReferenceEnabled">Whether the API reference page is served.</param>
/// <param name="CommandsEnabled">Whether a token can be made to send commands.</param>
public record ApiTokenOptionsDto(bool ReferenceEnabled, bool CommandsEnabled);

/// <summary>A token just made: <paramref name="Token"/> is shown this once and never again.</summary>
public record CreatedApiTokenDto(ApiTokenDto Details, string Token);
