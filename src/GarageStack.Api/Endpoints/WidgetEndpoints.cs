using GarageStack.Api.Reference;
using GarageStack.Api.Security;
using GarageStack.Api.Services;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.Extensions.Localization;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace GarageStack.Api.Endpoints;

public static class WidgetEndpoints
{
    /// <summary>The header that carries WIDGET_API_KEY.</summary>
    public const string KeyHeader = "X-Widget-Key";

    public static IEndpointRouteBuilder MapWidgetEndpoints(this IEndpointRouteBuilder app)
    {
        // WIDGET_API_KEY, fixed for the process lifetime.
        var configuredKey = app.ServiceProvider.GetRequiredService<IConfiguration>()["Widget:ApiKey"];

        var group = app.MapGroup("/api/widget")
            .WithTags("Widget")
            .RequireRateLimiting("widget")
            .AddEndpointFilter(async (ctx, next) =>
            {
                if (string.IsNullOrWhiteSpace(configuredKey))
                    return ApiProblems.Problem(StatusCodes.Status503ServiceUnavailable, "widget.notConfigured",
                        "Widget API key is not configured. Set the WIDGET_API_KEY environment variable.");

                var providedKey = ctx.HttpContext.Request.Headers[KeyHeader].ToString();
                if (!SecretComparer.FixedTimeEquals(providedKey, configuredKey))
                    return Results.Unauthorized();

                return await next(ctx);
            })
            .ProducesStatus(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .AddOpenApiOperationTransformer((operation, context, _) =>
            {
                operation.Security =
                [
                    new() { [new OpenApiSecuritySchemeReference(OpenApiSetup.WidgetKeyScheme, context.Document)] = [] },
                ];
                return Task.CompletedTask;
            });

        group.MapGroup("/{vin}")
            .ResolvesVehicle()
            .MapGet("/status", async (
                HttpContext httpContext,
                ITelemetryRepository telemetry,
                VehicleFactsService facts,
                IStringLocalizer<WidgetStrings> localizer,
                CancellationToken ct) =>
            {
                var vehicle = httpContext.ResolvedVehicle();
                var snapshot = await telemetry.GetCurrentStateAsync(vehicle.Id, ct);
                return snapshot is null
                    ? Results.NoContent()
                    : Results.Ok(WidgetStatusDto.FromSnapshot(
                        VehicleEquipment.WithoutMissingEquipment(snapshot, vehicle), await facts.GetAsync(vehicle, ct), localizer));
            })
            .Produces<WidgetStatusDto>()
            .Produces(StatusCodes.Status204NoContent)
            .CodeSample(ApiReferenceText.HomepageWidgetSample, label: "Homepage services.yaml")
            .WithSummary("Get latest vehicle status for Homepage widget (requires X-Widget-Key header)");

        return app;
    }
}

public record WidgetStatusDto(
    // Timestamp
    DateTime RecordedAt,
    // Fuel / ICE
    double? FuelLevelPercent,
    double? FuelRangeKm,
    // EV / HV
    double? EvSocPercent,
    double? ElectricRangeKm,
    string? IsCharging,
    string? ChargerConnected,
    double? MileageSinceLastCharge,
    bool MileageSinceLastChargeCalculated,
    double? HvSocKwh,
    double? HvTotalCapacityKwh,
    double? HvVoltage,
    double? HvCurrent,
    double? HvPower,
    // Odometer and efficiency
    double? OdometerKm,
    double? MileageOfTheDayKm,
    bool MileageOfTheDayCalculated,
    double? PowerUsageOfDayKwh,
    bool PowerUsageOfDayCalculated,
    double? ElectricSharePercent,
    // State
    string? IsLocked,
    string? EngineRunning,
    string? ClimateOn,
    // Doors
    string? DriverDoorOpen,
    string? PassengerDoorOpen,
    string? RearLeftDoorOpen,
    string? RearRightDoorOpen,
    string? TrunkOpen,
    string? BonnetOpen,
    string? AnyDoorOpen,
    // Windows
    string? DriverWindowOpen,
    string? PassengerWindowOpen,
    string? RearLeftWindowOpen,
    string? RearRightWindowOpen,
    string? SunRoofOpen,
    string? AnyWindowOpen,
    // 12V battery
    double? BatteryVoltage,
    // Temperature
    double? InteriorTemperature,
    double? ExteriorTemperature,
    // Tyre pressures (bar)
    double? TyrePressureFrontLeft,
    double? TyrePressureFrontRight,
    double? TyrePressureRearLeft,
    double? TyrePressureRearRight,
    // Lights
    string? LightsMainBeam,
    string? LightsDippedBeam,
    string? LightsSide,
    // Speed & journey
    double? SpeedKmh,
    double? CurrentJourneyDistanceKm,
    // Online status
    string? IsAvailable,
    DateTime? LastVehicleStateAt,
    DateTime? LastChargeStateAt,
    // Charging session
    int? RemainingChargingTime,
    string? ChargingType,
    string? ChargingCableLock,
    double? ObcPowerSinglePhase,
    double? ObcPowerThreePhase,
    // Battery heating
    string? BatteryHeating,
    string? BatteryHeatingScheduleMode,
    string? BatteryHeatingScheduleStartTime,
    // Location extras
    double? Elevation,
    // Extended charge session
    string? BmsChargeStatus,
    double? LastChargeEndingPower,
    DateTime? ChargingLastEndAt,
    string? ChargingScheduleMode,
    string? ChargingScheduleStartTime,
    string? ChargingScheduleEndTime,
    int? OnboardChargerPlugStatus,
    int? OffboardChargerPlugStatus,
    // The Dutch registration (RDW), with RDW_ENABLED and a plate set
    DateOnly? ApkExpiresOn,
    int? ApkDaysLeft,
    int? OpenRecalls,
    string? WamInsured,
    // The maintenance item due first
    string? NextMaintenance,
    string? NextMaintenanceStatus,
    DateTime? NextMaintenanceDueDate,
    int? NextMaintenanceDaysLeft,
    double? NextMaintenanceKmLeft,
    // The newest trip, the one being driven included
    DateTime? LastTripStartedAt,
    DateTime? LastTripEndedAt,
    double? LastTripDistanceKm
)
{
    public static WidgetStatusDto FromSnapshot(TelemetrySnapshot s, VehicleFacts f, IStringLocalizer<WidgetStrings> l)
    {
        static string? Loc(bool? v, string trueKey, string falseKey, IStringLocalizer<WidgetStrings> l) =>
            v is null ? null : l[v.Value ? trueKey : falseKey].Value;

        // Returns true if any value is true, null if all values are null, false otherwise.
        static bool? AnyOf(params bool?[] vals)
        {
            if (vals.Any(v => v == true)) return true;
            if (vals.All(v => v == null)) return null;
            return false;
        }

        // Approximates "% of today's driving done on electric power" for PHEVs: the gateway
        // has no direct electric-vs-fuel mileage split, so this uses MileageSinceLastCharge
        // (distance covered since the last EV charge, a proxy for "electric-covered distance")
        // against MileageOfTheDay (today's total distance, all power sources). Since the last
        // charge can be several days ago while MileageOfTheDay only covers today, the ratio can
        // exceed 100% (e.g. charged 3 days ago, driven a little each day since) - capped rather
        // than treated as exact.
        // Only off the car's own counters: a distance GarageStack worked out is itself an estimate,
        // and a share built on it would be an estimate of an estimate.
        double? electricShare = s.MileageSinceLastCharge.HasValue && !s.MileageSinceLastChargeCalculated
            && s.MileageOfTheDay is > 0 && !s.MileageOfTheDayCalculated
            ? Math.Min(100, Math.Round(s.MileageSinceLastCharge.Value / s.MileageOfTheDay!.Value * 100))
            : null;

        var anyDoorOpen = AnyOf(s.DriverDoorOpen, s.PassengerDoorOpen,
            s.RearLeftDoorOpen, s.RearRightDoorOpen, s.TrunkOpen, s.BonnetOpen);

        var anyWindowOpen = AnyOf(s.DriverWindowOpen, s.PassengerWindowOpen,
            s.RearLeftWindowOpen, s.RearRightWindowOpen, s.SunRoofOpen);

        return new WidgetStatusDto(
            RecordedAt: s.RecordedAt,
            FuelLevelPercent: s.FuelLevelPercent,
            FuelRangeKm: s.FuelRangeKm,
            EvSocPercent: s.EvSocPercent,
            ElectricRangeKm: s.ElectricRangeKm,
            IsCharging: Loc(s.IsCharging, "ChargingYes", "ChargingNo", l),
            ChargerConnected: Loc(s.ChargerConnected, "PluggedIn", "Unplugged", l),
            MileageSinceLastCharge: s.MileageSinceLastCharge,
            MileageSinceLastChargeCalculated: s.MileageSinceLastChargeCalculated,
            HvSocKwh: s.HvSocKwh,
            HvTotalCapacityKwh: s.HvTotalCapacityKwh,
            HvVoltage: s.HvVoltage,
            HvCurrent: s.HvCurrent,
            HvPower: s.HvPower,
            OdometerKm: s.OdometerKm,
            MileageOfTheDayKm: s.MileageOfTheDay,
            MileageOfTheDayCalculated: s.MileageOfTheDayCalculated,
            PowerUsageOfDayKwh: s.PowerUsageOfDay.HasValue
                ? Math.Round(s.PowerUsageOfDay.Value, 2)
                : null,
            PowerUsageOfDayCalculated: s.PowerUsageOfDayCalculated,
            ElectricSharePercent: electricShare,
            IsLocked: Loc(s.IsLocked, "Locked", "Unlocked", l),
            EngineRunning: Loc(s.EngineRunning, "EngineOn", "EngineOff", l),
            ClimateOn: Loc(s.ClimateOn, "On", "Off", l),
            DriverDoorOpen: Loc(s.DriverDoorOpen, "Open", "Closed", l),
            PassengerDoorOpen: Loc(s.PassengerDoorOpen, "Open", "Closed", l),
            RearLeftDoorOpen: Loc(s.RearLeftDoorOpen, "Open", "Closed", l),
            RearRightDoorOpen: Loc(s.RearRightDoorOpen, "Open", "Closed", l),
            TrunkOpen: Loc(s.TrunkOpen, "Open", "Closed", l),
            BonnetOpen: Loc(s.BonnetOpen, "Open", "Closed", l),
            AnyDoorOpen: Loc(anyDoorOpen, "Open", "Closed", l),
            DriverWindowOpen: Loc(s.DriverWindowOpen, "Open", "Closed", l),
            PassengerWindowOpen: Loc(s.PassengerWindowOpen, "Open", "Closed", l),
            RearLeftWindowOpen: Loc(s.RearLeftWindowOpen, "Open", "Closed", l),
            RearRightWindowOpen: Loc(s.RearRightWindowOpen, "Open", "Closed", l),
            SunRoofOpen: Loc(s.SunRoofOpen, "Open", "Closed", l),
            AnyWindowOpen: Loc(anyWindowOpen, "Open", "Closed", l),
            BatteryVoltage: s.BatteryVoltage,
            InteriorTemperature: s.InteriorTemperature,
            ExteriorTemperature: s.ExteriorTemperature,
            TyrePressureFrontLeft: s.TyrePressureFrontLeft,
            TyrePressureFrontRight: s.TyrePressureFrontRight,
            TyrePressureRearLeft: s.TyrePressureRearLeft,
            TyrePressureRearRight: s.TyrePressureRearRight,
            LightsMainBeam: Loc(s.LightsMainBeam, "On", "Off", l),
            LightsDippedBeam: Loc(s.LightsDippedBeam, "On", "Off", l),
            LightsSide: Loc(s.LightsSide, "On", "Off", l),
            SpeedKmh: s.Speed,
            CurrentJourneyDistanceKm: s.CurrentJourneyDistance,
            IsAvailable: Loc(s.IsAvailable, "Online", "Offline", l),
            LastVehicleStateAt: s.LastVehicleStateAt,
            LastChargeStateAt: s.LastChargeStateAt,
            RemainingChargingTime: s.RemainingChargingTime,
            ChargingType: s.ChargingType,
            ChargingCableLock: Loc(s.ChargingCableLock, "Locked", "Unlocked", l),
            ObcPowerSinglePhase: s.ObcPowerSinglePhase,
            ObcPowerThreePhase: s.ObcPowerThreePhase,
            BatteryHeating: Loc(s.BatteryHeating, "On", "Off", l),
            BatteryHeatingScheduleMode: s.BatteryHeatingScheduleMode,
            BatteryHeatingScheduleStartTime: s.BatteryHeatingScheduleStartTime,
            Elevation: s.Elevation,
            BmsChargeStatus: s.BmsChargeStatus,
            LastChargeEndingPower: s.LastChargeEndingPower,
            ChargingLastEndAt: s.ChargingLastEndAt,
            ChargingScheduleMode: s.ChargingScheduleMode,
            ChargingScheduleStartTime: s.ChargingScheduleStartTime,
            ChargingScheduleEndTime: s.ChargingScheduleEndTime,
            OnboardChargerPlugStatus: s.OnboardChargerPlugStatus,
            OffboardChargerPlugStatus: s.OffboardChargerPlugStatus,
            ApkExpiresOn: f.ApkExpiresOn,
            ApkDaysLeft: f.ApkDaysLeft,
            OpenRecalls: f.OpenRecalls,
            WamInsured: Loc(f.WamInsured, "Insured", "Uninsured", l),
            NextMaintenance: f.NextMaintenance,
            NextMaintenanceStatus: f.NextMaintenanceStatus switch
            {
                null => null,
                "ok" => l["MaintenanceOk"].Value,
                "dueSoon" => l["MaintenanceDueSoon"].Value,
                "overdue" => l["MaintenanceOverdue"].Value,
                _ => l["MaintenanceUnknown"].Value,
            },
            NextMaintenanceDueDate: f.NextMaintenanceDueDate,
            NextMaintenanceDaysLeft: f.NextMaintenanceDaysLeft,
            NextMaintenanceKmLeft: f.NextMaintenanceKmLeft,
            LastTripStartedAt: f.LastTripStartedAt,
            LastTripEndedAt: f.LastTripEndedAt,
            LastTripDistanceKm: f.LastTripDistanceKm
        );
    }
}
