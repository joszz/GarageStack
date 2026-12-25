using System.ComponentModel;
using GarageStack.Api.Endpoints;
using GarageStack.Api.Services;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace GarageStack.Api.Mcp;

/// <summary>The cars, and how one stands right now.</summary>
[McpServerToolType]
internal sealed class VehicleTools(McpContext context, IVehicleRepository vehicles, ITelemetryRepository telemetry, VehicleFactsService facts)
{
    [McpServerTool(Name = "list_vehicles", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List the cars in GarageStack: VIN, the user's own name for it (null when not given), model, drivetrain (hev, phev, bev) and battery size. Other tools take one of these VINs; with a single car they can be left out.")]
    public async Task<IReadOnlyList<VehicleListItemDto>> ListVehicles(CancellationToken ct) =>
        [.. (await vehicles.GetAllAsync(ct)).Select(v => VehicleListItemDto.From(v, context.Defaults))];

    [McpServerTool(Name = "get_vehicle_status", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("How the car stands now: charge or fuel and range, charging, locks, open doors and windows, climate, temperatures, 12 V battery, tyre pressures, position and where it parked, plus the APK, recalls, next maintenance and last trip.")]
    public async Task<McpVehicleStatus> GetVehicleStatus(
        [Description("The car's VIN; leave out when there is one car.")] string? vin = null,
        [Description("IANA time zone for the times, such as Europe/Amsterdam; default the server's.")] string? timeZone = null,
        CancellationToken ct = default)
    {
        var vehicle = await context.VehicleAsync(vin, ct);
        var zone = context.Zone(timeZone);
        var snapshot = await telemetry.GetCurrentStateAsync(vehicle.Id, ct)
            ?? throw new McpException("This car has not reported anything yet.");
        return McpVehicleStatus.From(
            vehicle, context.VehicleType(vehicle), VehicleEquipment.WithoutMissingEquipment(snapshot, vehicle),
            await facts.GetAsync(vehicle, ct), zone);
    }
}

/// <summary>
/// A car as it stands, for a model to read: units in the names, times in the asked zone, nulls
/// left out. <c>OpenDoors</c> and <c>OpenWindows</c> name what is open (empty when all is shut,
/// absent when the car reports none of it).
/// </summary>
internal sealed record McpVehicleStatus(
    string Vin,
    string VehicleType,
    DateTimeOffset RecordedAt,
    DateTimeOffset? LastHeardFromCarAt,
    bool? Online,
    double? OdometerKm,
    double? BatteryPercent,
    double? ElectricRangeKm,
    bool? ElectricRangeEstimated,
    double? FuelPercent,
    double? FuelRangeKm,
    bool? Charging,
    bool? PluggedIn,
    string? ChargingKind,
    int? ChargingMinutesLeft,
    int? ChargeTargetPercent,
    double? DistanceSinceChargeKm,
    bool? DistanceSinceChargeEstimated,
    double? DistanceTodayKm,
    bool? DistanceTodayEstimated,
    bool? Locked,
    bool? EngineRunning,
    bool? ClimateOn,
    IReadOnlyList<string>? OpenDoors,
    IReadOnlyList<string>? OpenWindows,
    double? InsideTemperatureC,
    double? OutsideTemperatureC,
    double? Battery12VVolts,
    McpTyrePressures? TyrePressuresBar,
    McpPosition? Position,
    McpParked? Parked,
    McpRegistrationFacts? Registration,
    McpNextMaintenance? NextMaintenance,
    McpLastTrip? LastTrip)
{
    public static McpVehicleStatus From(Vehicle vehicle, string vehicleType, TelemetrySnapshot s, VehicleFacts f, TimeZoneInfo zone) => new(
        vehicle.Vin,
        vehicleType,
        McpTime.Local(s.RecordedAt, zone),
        McpTime.Local(s.LastVehicleStateAt, zone),
        s.IsAvailable,
        McpTime.Round(s.OdometerKm, 0),
        McpTime.Round(s.EvSocPercent, 0),
        McpTime.Round(s.ElectricRangeKm, 0),
        s.ElectricRangeEstimated ? true : null,
        // A BEV has no tank: whatever it sends there means nothing.
        vehicleType == "bev" ? null : McpTime.Round(s.FuelLevelPercent, 0),
        vehicleType == "bev" ? null : McpTime.Round(s.FuelRangeKm, 0),
        s.IsCharging,
        s.ChargerConnected,
        Core.Helpers.ChargingKind.FromGateway(s.ChargingType),
        s.RemainingChargingTime,
        s.SocTargetPercent,
        McpTime.Round(s.MileageSinceLastCharge, 1),
        s.MileageSinceLastCharge is null ? null : s.MileageSinceLastChargeCalculated,
        McpTime.Round(s.MileageOfTheDay, 1),
        s.MileageOfTheDay is null ? null : s.MileageOfTheDayCalculated,
        s.IsLocked,
        s.EngineRunning,
        s.ClimateOn,
        Open(("driver", s.DriverDoorOpen), ("passenger", s.PassengerDoorOpen), ("rearLeft", s.RearLeftDoorOpen),
            ("rearRight", s.RearRightDoorOpen), ("boot", s.TrunkOpen), ("bonnet", s.BonnetOpen)),
        Open(("driver", s.DriverWindowOpen), ("passenger", s.PassengerWindowOpen), ("rearLeft", s.RearLeftWindowOpen),
            ("rearRight", s.RearRightWindowOpen), ("sunroof", s.SunRoofOpen)),
        McpTime.Round(s.InteriorTemperature, 1),
        McpTime.Round(s.ExteriorTemperature, 1),
        McpTime.Round(s.BatteryVoltage, 2),
        McpTyrePressures.From(s.TyrePressureFrontLeft, s.TyrePressureFrontRight, s.TyrePressureRearLeft, s.TyrePressureRearRight),
        s.Latitude is { } lat && s.Longitude is { } lon
            ? new McpPosition(lat, lon, McpTime.Round(s.Speed, 0), McpTime.Round(s.Elevation, 0))
            : null,
        vehicle.ParkedLatitude is { } parkedLat && vehicle.ParkedLongitude is { } parkedLon
            ? new McpParked(parkedLat, parkedLon, McpTime.Local(vehicle.LastParkedAt, zone))
            : null,
        f.HasRdw ? new McpRegistrationFacts(f.ApkExpiresOn, f.ApkDaysLeft, f.OpenRecalls, f.WamInsured) : null,
        f.NextMaintenance is { } name
            ? new McpNextMaintenance(name, f.NextMaintenanceStatus, McpTime.Local(f.NextMaintenanceDueDate, zone), f.NextMaintenanceDaysLeft, f.NextMaintenanceKmLeft)
            : null,
        f.LastTripStartedAt is { } started
            ? new McpLastTrip(McpTime.Local(started, zone), McpTime.Local(f.LastTripEndedAt, zone), f.LastTripDistanceKm, f.LastTripInProgress == true ? true : null)
            : null);

    // What is open, by name; empty when all of it is shut, null when the car reports none of it.
    internal static IReadOnlyList<string>? Open(params (string Name, bool? IsOpen)[] parts) =>
        parts.All(p => p.IsOpen is null) ? null : [.. parts.Where(p => p.IsOpen == true).Select(p => p.Name)];
}

internal sealed record McpTyrePressures(double? FrontLeft, double? FrontRight, double? RearLeft, double? RearRight)
{
    public static McpTyrePressures? From(double? frontLeft, double? frontRight, double? rearLeft, double? rearRight) =>
        frontLeft is null && frontRight is null && rearLeft is null && rearRight is null
            ? null
            : new(McpTime.Round(frontLeft, 2), McpTime.Round(frontRight, 2), McpTime.Round(rearLeft, 2), McpTime.Round(rearRight, 2));
}

internal sealed record McpPosition(double Latitude, double Longitude, double? SpeedKmh, double? ElevationM);

internal sealed record McpParked(double Latitude, double Longitude, DateTimeOffset? Since);

internal sealed record McpRegistrationFacts(DateOnly? ApkExpiresOn, int? ApkDaysLeft, int? OpenRecalls, bool? Insured);

internal sealed record McpNextMaintenance(string Name, string? Status, DateTimeOffset? DueDate, int? DaysLeft, double? KmLeft);

internal sealed record McpLastTrip(DateTimeOffset StartedAt, DateTimeOffset? EndedAt, double? DistanceKm, bool? InProgress);
