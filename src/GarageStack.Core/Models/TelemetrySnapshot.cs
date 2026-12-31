using System.ComponentModel.DataAnnotations.Schema;

namespace GarageStack.Core.Models;

public sealed record BatteryLevel(double? SocPercent, double? HvSocKwh, double? HvTotalCapacityKwh);

public class TelemetrySnapshot
{
    public long Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;

    public double? FuelLevelPercent { get; set; }
    public double? FuelRangeKm { get; set; }
    public double? OdometerKm { get; set; }

    public bool? IsLocked { get; set; }
    public bool? EngineRunning { get; set; }
    public bool? ClimateOn { get; set; }
    // The gateway's remote climate state as it sends it: "on", "off", "front" (front window
    // defrost) or "blowingonly" (fan only). ClimateOn folds the last two into on.
    public string? ClimateMode { get; set; }

    public bool? DriverDoorOpen { get; set; }
    public bool? PassengerDoorOpen { get; set; }
    public bool? RearLeftDoorOpen { get; set; }
    public bool? RearRightDoorOpen { get; set; }
    public bool? TrunkOpen { get; set; }
    public bool? BonnetOpen { get; set; }

    public bool? DriverWindowOpen { get; set; }
    public bool? PassengerWindowOpen { get; set; }
    public bool? RearLeftWindowOpen { get; set; }
    public bool? RearRightWindowOpen { get; set; }

    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? Speed { get; set; }
    public double? Heading { get; set; }

    public double? BatteryVoltage { get; set; }
    public double? InteriorTemperature { get; set; }
    public double? ExteriorTemperature { get; set; }

    public double? EvSocPercent { get; set; }
    // km the car estimates the traction battery alone will cover, on a BEV and a PHEV alike
    public double? ElectricRangeKm { get; set; }
    public bool? IsCharging { get; set; }
    public bool? SunRoofOpen { get; set; }
    public double? TyrePressureFrontLeft { get; set; }
    public double? TyrePressureFrontRight { get; set; }
    public double? TyrePressureRearLeft { get; set; }
    public double? TyrePressureRearRight { get; set; }

    public double? MileageOfTheDay { get; set; }
    // The day's energy counter as the gateway publishes it: kWh out of the traction battery on a
    // plug-in car, but the trip computer's fuel in hundredths of a litre on a plain hybrid.
    public double? PowerUsageOfDay { get; set; }
    public double? MileageSinceLastCharge { get; set; }

    /// <summary>
    /// True when the distance since the last charge was worked out from the odometer rather than reported by the car. Only the current-state view sets it; it is not stored, merged or exported.
    /// </summary>
    [NotMapped]
    public bool MileageSinceLastChargeCalculated { get; set; }

    /// <summary>
    /// True when today's distance was worked out from the odometer rather than reported by the car. Only the current-state view sets it; it is not stored, merged or exported.
    /// </summary>
    [NotMapped]
    public bool MileageOfTheDayCalculated { get; set; }

    /// <summary>
    /// True when today's energy was worked out from the state of charge rather than reported by the car (see <see cref="Helpers.BatteryUse"/>). Only the current-state view sets it; it is not stored, merged or exported.
    /// </summary>
    [NotMapped]
    public bool PowerUsageOfDayCalculated { get; set; }

    /// <summary>
    /// True when the energy since the last charge was worked out from the state of charge rather than reported by the car. Only the current-state view sets it; it is not stored, merged or exported.
    /// </summary>
    [NotMapped]
    public bool PowerUsageSinceLastChargeCalculated { get; set; }

    /// <summary>
    /// True when the electric range was worked out from the state of charge, as the car reports
    /// its rated range rather than a live one (see <see cref="Helpers.RatedElectricRange"/>). Only
    /// the current-state view sets it; it is not stored, merged or exported.
    /// </summary>
    [NotMapped]
    public bool ElectricRangeEstimated { get; set; }

    /// <summary>
    /// True when the newest outside temperature is a 0 the parked car sent without measuring (see
    /// <see cref="Helpers.OutsideTemperature"/>), and <c>ExteriorTemperature</c> is null. Only
    /// the current-state view sets it; it is not stored, merged or exported.
    /// </summary>
    [NotMapped]
    public bool ExteriorTemperatureUnmeasured { get; set; }

    /// <summary>
    /// The voltage the 12V battery did not rise above over its last five minutes or more of readings (see <see cref="Helpers.AuxBattery"/>), which is what to hold against a warning level: one low reading in <c>BatteryVoltage</c> can be a dip. Null when the readings do not reach back that far. Only the current-state view sets it; it is not stored, merged or exported.
    /// </summary>
    [NotMapped]
    public double? BatteryVoltageSustained { get; set; }

    // HV drivetrain (hybrid/EV high-voltage system)
    public double? HvVoltage { get; set; }
    public double? HvCurrent { get; set; }
    public double? HvPower { get; set; }
    public double? HvSocKwh { get; set; }
    public double? HvTotalCapacityKwh { get; set; }
    // kWh, as published by the gateway
    public double? PowerUsageSinceLastCharge { get; set; }
    public bool? ChargerConnected { get; set; }
    public bool? HvBatteryActive { get; set; }

    // Lights
    public bool? LightsMainBeam { get; set; }
    public bool? LightsDippedBeam { get; set; }
    public bool? LightsSide { get; set; }

    // Climate extras
    public double? RemoteTemperature { get; set; }
    public int? HeatedSeatFrontLeft { get; set; }
    public int? HeatedSeatFrontRight { get; set; }
    public bool? RearWindowDefroster { get; set; }
    public bool? SteeringWheelHeating { get; set; }

    // Online / availability
    public bool? IsAvailable { get; set; }
    public DateTime? LastVehicleStateAt { get; set; }
    public DateTime? LastChargeStateAt { get; set; }

    // Active journey
    public double? CurrentJourneyDistance { get; set; }

    // Charging session
    public string? ChargingType { get; set; }
    public bool? ChargingCableLock { get; set; }
    public int? RemainingChargingTime { get; set; }
    public string? BmsChargeStatus { get; set; }
    public int? OnboardChargerPlugStatus { get; set; }
    public int? OffboardChargerPlugStatus { get; set; }
    public double? LastChargeEndingPower { get; set; }
    public DateTime? ChargingLastStartAt { get; set; }
    public DateTime? ChargingLastEndAt { get; set; }
    // Why the car stopped charging, as the gateway names it (CHARGER_PORT_OVER_TEMPERATURE). The
    // gateway sends it only while the car reports one, so the newest value on record can belong
    // to a charge that ended long ago: read it from one poll (GetNewestChargingReportAsync).
    public string? ChargingStopReason { get; set; }
    // The charge level the car stops at, in percent, and the current it draws: 6A, 8A, 16A or Max.
    public int? SocTargetPercent { get; set; }
    public string? ChargeCurrentLimit { get; set; }
    public string? ChargingScheduleMode { get; set; }
    public string? ChargingScheduleStartTime { get; set; }
    public string? ChargingScheduleEndTime { get; set; }

    // OBC (onboard charger)
    public double? ObcCurrent { get; set; }
    public double? ObcVoltage { get; set; }
    public double? ObcPowerSinglePhase { get; set; }
    public double? ObcPowerThreePhase { get; set; }

    // Battery heating
    public bool? BatteryHeating { get; set; }
    public string? BatteryHeatingScheduleMode { get; set; }
    public string? BatteryHeatingScheduleStartTime { get; set; }

    // Location extras
    public double? Elevation { get; set; }

    public TelemetrySnapshot Clone() => (TelemetrySnapshot)MemberwiseClone();
}
