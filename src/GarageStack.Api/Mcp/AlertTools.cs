using System.ComponentModel;
using GarageStack.Core.Interfaces;
using ModelContextProtocol.Server;

namespace GarageStack.Api.Mcp;

/// <summary>What GarageStack told the driver about.</summary>
[McpServerToolType]
internal sealed class AlertTools(McpContext context, INotificationRepository notifications)
{
    internal const int DefaultLimit = 20;
    internal const int MaxLimit = 100;

    // A car's own are picked out of the newest ones: as many as the bell keeps at most.
    private const int ReadLimit = 500;

    [McpServerTool(Name = "get_recent_alerts", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The newest notifications GarageStack sent: alerts (left unlocked, window open, tyre losing air, 12 V battery low, moved while parked, ...), reminders and the weekly and monthly summaries, newest first.")]
    public async Task<IReadOnlyList<McpAlert>> GetRecentAlerts(
        [Description("Only this car's, and those about no car; leave out for all of them.")] string? vin = null,
        [Description("How many, 1 to 100; default 20.")] int limit = DefaultLimit,
        [Description("IANA time zone for the times, such as Europe/Amsterdam; default the server's.")] string? timeZone = null,
        CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, MaxLimit);
        var zone = context.Zone(timeZone);
        int? vehicleId = string.IsNullOrWhiteSpace(vin) ? null : (await context.VehicleAsync(vin, ct)).Id;

        var list = await notifications.ListAsync(vehicleId is null ? limit : ReadLimit, ct);
        return [.. list
            .Where(n => vehicleId is null || n.VehicleId is null || n.VehicleId == vehicleId)
            .Take(limit)
            .Select(n => new McpAlert(McpTime.Local(n.CreatedAt, zone), n.Title, n.Body, n.Category, n.IsArchived ? true : null))];
    }
}

internal sealed record McpAlert(DateTimeOffset At, string Title, string Body, string? Category, bool? Archived);
