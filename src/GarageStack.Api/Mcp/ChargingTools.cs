using System.ComponentModel;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using ModelContextProtocol.Server;

namespace GarageStack.Api.Mcp;

/// <summary>Where and how the car charged.</summary>
[McpServerToolType]
internal sealed class ChargingTools(McpContext context, ITelemetryRepository telemetry)
{
    [McpServerTool(Name = "get_charge_sessions", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List the charge sessions in a period, newest first: start and end, charge level before and after, kWh added, top power, AC or DC, and where. A plain hybrid (hev) never plugs in and has none. Default the last 30 days, at most 366.")]
    public async Task<McpChargeSessions> GetChargeSessions(
        [Description("The car's VIN; leave out when there is one car.")] string? vin = null,
        [Description("First day, yyyy-MM-dd, included.")] string? from = null,
        [Description("Last day, yyyy-MM-dd, included; default today.")] string? to = null,
        [Description("IANA time zone the days and times are in, such as Europe/Amsterdam; default the server's.")] string? timeZone = null,
        CancellationToken ct = default)
    {
        var vehicle = await context.VehicleAsync(vin, ct);
        var period = context.Period(from, to, timeZone, defaultDays: 30, maxDays: 366);
        if (!ChargeSessionHistory.Applies(context.VehicleType(vehicle)))
            return new McpChargeSessions(period.First, period.Last, 0, null, [], "A plain hybrid does not plug in, so it has no charge sessions.");

        var (start, end) = period.Utc;
        var sessions = (await telemetry.GetChargeSessionsAsync(vehicle.Id, start, end, ct))
            .OrderByDescending(s => s.StartedAt)
            .ToList();
        var energyScale = await context.EnergyScaleAsync(vehicle, telemetry, ct);
        return new McpChargeSessions(
            period.First, period.Last, sessions.Count,
            McpTime.Round(sessions.Sum(s => s.BatteryEnergyGainedKwh ?? 0) * energyScale, 1),
            [.. sessions.Select(s => McpChargeSession.From(s, period, energyScale))],
            null);
    }
}

internal sealed record McpChargeSessions(
    DateOnly From, DateOnly To, int SessionCount, double? EnergyAddedKwh, IReadOnlyList<McpChargeSession> Sessions, string? Note);

/// <summary>A charge. <c>Unseen</c>: no reading caught it; it is rebuilt from the car's own last start and end times.</summary>
internal sealed record McpChargeSession(
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    double? DurationMinutes,
    double? StartPercent,
    double? EndPercent,
    double? EnergyAddedKwh,
    double? MaxPowerKw,
    string? Kind,
    double? OdometerKm,
    double? Latitude,
    double? Longitude,
    bool? Unseen)
{
    public static McpChargeSession From(ChargeSession s, McpPeriod period, double? energyScale) => new(
        period.Local(s.StartedAt),
        period.Local(s.EndedAt),
        s.EndedAt is { } ended ? Math.Round((ended - s.StartedAt).TotalMinutes) : null,
        McpTime.Round(s.StartSocPercent, 0),
        McpTime.Round(s.EndSocPercent, 0),
        McpTime.Round(s.BatteryEnergyGainedKwh * energyScale, 1),
        McpTime.Round(s.MaxPowerKw, 1),
        ChargingKind.FromGateway(s.ChargingType),
        McpTime.Round(s.OdometerKm, 0),
        McpTime.Round(s.Latitude, 6),
        McpTime.Round(s.Longitude, 6),
        s.IsUnseen ? true : null);
}
