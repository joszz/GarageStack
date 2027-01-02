using System.Reflection;
using System.Text.Json;
using GarageStack.Api.Authentication;
using GarageStack.Api.Endpoints;
using GarageStack.Api.Mcp;
using GarageStack.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GarageStack.Tests;

public class McpToolsTests
{
    /// <summary>
    /// Every tool the MCP server offers. A token may POST to it, so what keeps it to reading is this
    /// list: a new tool is added here on purpose, after checking it only reads.
    /// </summary>
    internal static readonly string[] ExpectedTools =
    [
        "list_vehicles",
        "get_vehicle_status",
        "get_trips",
        "get_trip_route",
        "get_visited_places",
        "get_place_visits",
        "get_climate_schedules",
        "get_charge_sessions",
        "get_period_summary",
        "get_daily_stats",
        "get_tyre_health",
        "get_maintenance",
        "get_registration",
        "get_recent_alerts",
    ];

    // The tools as the server registers them, which is what a client is offered.
    private static List<Tool> RegisteredTools()
    {
        using var services = new ServiceCollection().AddLogging().AddGarageStackMcp(null).BuildServiceProvider();
        return [.. services.GetServices<McpServerTool>().Select(t => t.ProtocolTool)];
    }

    [Fact]
    public void TheToolList_IsExactlyTheReviewedOne()
    {
        Assert.Equal(ExpectedTools.Order(), RegisteredTools().Select(t => t.Name).Order());
    }

    [Fact]
    public void EveryTool_IsMarkedReadOnly_NotDestructive_AndClosedWorld()
    {
        Assert.All(RegisteredTools(), t =>
        {
            Assert.True(t.Annotations?.ReadOnlyHint, $"{t.Name} is not ReadOnly");
            Assert.False(t.Annotations?.DestructiveHint, $"{t.Name} is Destructive");
            Assert.False(t.Annotations?.OpenWorldHint, $"{t.Name} reaches outside GarageStack");
        });
    }

    [Fact]
    public void EveryToolClass_IsRegistered()
    {
        var declared = typeof(McpSetup).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods())
            .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .OfType<string>();

        Assert.Equal(declared.Order(), RegisteredTools().Select(t => t.Name).Order());
    }

    [Fact]
    public void AToken_MayPostToTheMcpServer_AndNowhereElse()
    {
        Assert.Null(ApiTokenAuthentication.Refusal("POST", McpSetup.Path));
        Assert.Equal("token.readOnly", ApiTokenAuthentication.Refusal("POST", "/api/mcp/other")?.Code);
        Assert.Equal("token.readOnly", ApiTokenAuthentication.Refusal("POST", "/api/vehicles/FAKEVN00000000001/commands/lock")?.Code);
        Assert.Equal("token.readOnly", ApiTokenAuthentication.Refusal("DELETE", McpSetup.Path)?.Code);
        Assert.Equal("token.sessionOnly", ApiTokenAuthentication.Refusal("GET", ExportEndpoints.Path)?.Code);
    }

    [Fact]
    public void Results_LeaveNullsOut_AndWriteNaNAsNull()
    {
        var json = JsonSerializer.Serialize(
            new McpTyrePressures(2.5, null, double.NaN, 2.4), McpSetup.SerializerOptions);

        Assert.Equal("""{"frontLeft":2.5,"rearLeft":null,"rearRight":2.4}""", json);
    }

    [Fact]
    public void Thin_KeepsTheFirstAndLast_AndAtMostTheLimit()
    {
        var points = Enumerable.Range(0, 1000).ToList();

        var thinned = TripTools.Thin(points, 300);

        Assert.Equal(300, thinned.Count);
        Assert.Equal(0, thinned[0]);
        Assert.Equal(999, thinned[^1]);
        Assert.Equal(thinned.Order(), thinned);
        Assert.Same(points, TripTools.Thin(points, 1000));
    }

    [Fact]
    public void APlace_IsItsDisplayName_ElseBuiltFromItsParts()
    {
        Assert.Equal("Dam 1, Amsterdam", McpPlace.Describe(new PlaceAddress("Dam 1, Amsterdam", "Dam", "1", "Amsterdam", null, "nl")));
        Assert.Equal("Dam 1, Amsterdam, NL", McpPlace.Describe(new PlaceAddress(null, "Dam", "1", "Amsterdam", null, "nl")));
        Assert.Null(McpPlace.Describe(PlaceAddress.Empty));
        Assert.Null(McpPlace.Describe(null));
    }

    [Fact]
    public void Open_NamesWhatIsOpen_EmptyWhenShut_NullWhenUnknown()
    {
        Assert.Equal(["boot"], McpVehicleStatus.Open(("driver", false), ("boot", true), ("bonnet", null)));
        Assert.Empty(McpVehicleStatus.Open(("driver", false), ("boot", false))!);
        Assert.Null(McpVehicleStatus.Open(("driver", null), ("boot", null)));
    }

    [Fact]
    public void ADay_IsInLitresForAHybrid_AndKwhForABev_WithConsumptionOnlyPastFiveKm()
    {
        var day = new DailyStat(new DateOnly(2026, 12, 1), 80, 50, null, null, null, null, 12.4,
            CounterTotal: 450, DistanceKm: 90);

        var hybrid = McpDay.From(day, "hev");
        var bev = McpDay.From(day with { CounterTotal = 13.5 }, "bev");
        var shortHop = McpDay.From(day with { DistanceKm = 3 }, "bev");

        Assert.Equal(4.5, hybrid.FuelLitres);
        Assert.Null(hybrid.EnergyKwh);
        Assert.Equal(5.0, hybrid.PerHundredKm);
        Assert.Equal(13.5, bev.EnergyKwh);
        Assert.Equal(15.0, bev.PerHundredKm);
        Assert.Null(shortHop.PerHundredKm);
        Assert.Equal(50, hybrid.FuelPercent);
        Assert.Null(bev.FuelPercent);
    }
}
