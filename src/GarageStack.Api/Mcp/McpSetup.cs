using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using GarageStack.Api.Authentication;
using GarageStack.Api.Services;
using GarageStack.Core.Helpers;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GarageStack.Api.Mcp;

/// <summary>
/// GarageStack as a Model Context Protocol server, so an assistant (Open WebUI on a local model,
/// Home Assistant's MCP client, Claude) can answer questions about the car from its data. It only
/// reads: every tool calls read methods, and a test pins the tool list (McpToolsTests). It signs in
/// with a read-only API token only, never a session, and is stateless: each POST stands alone.
/// </summary>
internal static class McpSetup
{
    public const string Path = "/api/mcp";

    public const string RateLimitPolicy = "mcp";

    /// <summary>The log category of the line each tool call writes.</summary>
    internal const string LogCategory = "GarageStack.Mcp";

    internal const string Instructions =
        "Read-only access to a GarageStack dashboard for MG (SAIC) cars: how the car stands now, trips with their routes, " +
        "the places it goes to, charging, climate schedules, statistics over any period, tyres, maintenance and the Dutch registration (RDW). " +
        "With one car the vin can be left out; with several, call list_vehicles first. " +
        "Days and times are in the server's time zone unless timeZone is passed. " +
        "Units: km, km/h, kWh, litres, percent, bar, volts, degrees Celsius. " +
        "For totals over a period use get_period_summary rather than adding up get_trips or get_daily_stats.";

    /// <summary>How tool results are written: camelCase, nulls left out, NaN and infinity as null.</summary>
    internal static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();

    public static IServiceCollection AddGarageStackMcp(this IServiceCollection services, ReleaseVersion? version)
    {
        services.AddScoped<McpContext>();
        services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation { Name = "GarageStack", Version = version?.ToString() ?? "development" };
                options.ServerInstructions = Instructions;
            })
            .WithHttpTransport(options => options.Stateless = true)
            // Listed, not found by scanning, so a new tool is a deliberate change. One call per
            // class: the overload taking a list of types registers nothing for internal classes.
            .WithTools<VehicleTools>(SerializerOptions)
            .WithTools<TripTools>(SerializerOptions)
            .WithTools<PlaceTools>(SerializerOptions)
            .WithTools<ChargingTools>(SerializerOptions)
            .WithTools<StatisticsTools>(SerializerOptions)
            .WithTools<ClimateScheduleTools>(SerializerOptions)
            .WithTools<MaintenanceTools>(SerializerOptions)
            .WithTools<AlertTools>(SerializerOptions)
            .WithRequestFilters(filters => filters.AddCallToolFilter(LogCalls));
        return services;
    }

    public static IEndpointRouteBuilder MapGarageStackMcp(this IEndpointRouteBuilder app)
    {
        app.MapMcp(Path)
            // A token only: a session cookie would make the endpoint a target for a page in the
            // browser, and a token names who is asking in the log.
            .RequireAuthorization(policy => policy
                .AddAuthenticationSchemes(ApiTokenAuthentication.Scheme)
                .RequireAuthenticatedUser())
            .RequireRateLimiting(RateLimitPolicy)
            // Its own protocol, documented in documentation/MCP.md rather than the OpenAPI document.
            .ExcludeFromDescription();
        return app;
    }

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var options = new JsonSerializerOptions(McpJsonUtilities.DefaultOptions)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };
        options.Converters.Add(new FiniteDoubleConverter());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }

    // One line per call: which tool, for which token, how it ended and how long it took. Never the
    // arguments or the answer, which hold positions.
    private static McpRequestHandler<CallToolRequestParams, CallToolResult> LogCalls(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) => async (request, ct) =>
    {
        var logger = request.Services!.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory);
        var tool = LogRedaction.OneLine(request.Params?.Name ?? "?");
        var token = request.User is { } user ? LogRedaction.Account(SessionPrincipal.ResolveDisplayName(user)) : "?";
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await next(request, ct);
            logger.LogInformation("MCP tool {Tool} for token {Token}: {Outcome} in {ElapsedMs} ms",
                tool, token, result.IsError == true ? "error" : "ok", (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return result;
        }
        catch (McpException ex)
        {
            logger.LogInformation("MCP tool {Tool} for token {Token}: refused ({Reason}) in {ElapsedMs} ms",
                tool, token, LogRedaction.Vins(LogRedaction.OneLine(ex.Message)), (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "MCP tool {Tool} for token {Token} failed after {ElapsedMs} ms",
                tool, token, (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw;
        }
    };
}
