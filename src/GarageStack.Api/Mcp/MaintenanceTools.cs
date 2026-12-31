using System.ComponentModel;
using GarageStack.Api.Endpoints;
using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;
using GarageStack.Data.Services;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace GarageStack.Api.Mcp;

/// <summary>What the car needs: its services, and what the Dutch registry says about it.</summary>
[McpServerToolType]
internal sealed class MaintenanceTools(
    McpContext context, IMaintenanceRepository maintenance, IReminderRepository reminders, ITelemetryRepository telemetry, RdwLookups rdw, RdwOptions rdwOptions)
{
    [McpServerTool(Name = "get_maintenance", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The maintenance items the driver keeps (service, tyres, brake fluid, ...) with their interval, last service and whether they are ok, due soon or overdue against today's odometer (expectedDueDate: around when one due by distance comes due at the recent driving pace), plus every service logged with a cost, latest first, and the driver's own reminders by date, soonest first.")]
    public async Task<McpMaintenance> GetMaintenance(
        [Description("The car's VIN; leave out when there is one car.")] string? vin = null,
        CancellationToken ct = default)
    {
        var vehicle = await context.VehicleAsync(vin, ct);
        var use = await CarUse.ReadAsync(telemetry, vehicle.Id, context.Clock, ct);
        var items = await maintenance.ListAsync(vehicle.Id, ct);
        var costs = await maintenance.ListCostsAsync(vehicle.Id, ct);
        return new McpMaintenance(
            use.OdometerKm is { } km ? Math.Round(km) : null,
            [.. items.Select(item => MaintenanceEndpoints.ToDto(item, use))],
            [.. costs.Select(c => new MaintenanceCostDto(c.MaintenanceItemId, c.ItemName, c.PerformedAt, c.Cost))],
            [.. (await reminders.ListAsync(vehicle.Id, ct)).Select(ReminderEndpoints.ToDto)]);
    }

    [McpServerTool(Name = "get_registration", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("What the Dutch vehicle registry (RDW) last said about the car's licence plate: make and model, APK (MOT) expiry and days left, insurance (WAM), and recalls, open and repaired. Only on deployments with RDW lookups switched on.")]
    public async Task<RdwStatusDto> GetRegistration(
        [Description("The car's VIN; leave out when there is one car.")] string? vin = null,
        CancellationToken ct = default)
    {
        if (!rdwOptions.Enabled)
            throw new McpException("RDW lookups are switched off on this deployment (RDW_ENABLED).");

        var vehicle = await context.VehicleAsync(vin, ct);
        return RdwEndpoints.ToDto(vehicle.LicensePlate, await rdw.GetForPlateAsync(vehicle, ct), context.UtcNow);
    }
}

internal sealed record McpMaintenance(
    double? OdometerKm, IReadOnlyList<MaintenanceItemDto> Items, IReadOnlyList<MaintenanceCostDto> Costs, IReadOnlyList<ReminderDto> Reminders);
