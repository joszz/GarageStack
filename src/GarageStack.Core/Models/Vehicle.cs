namespace GarageStack.Core.Models;

public class Vehicle
{
    public int Id { get; set; }
    public string Vin { get; set; } = string.Empty;
    public string? Model { get; set; }
    public string? Series { get; set; }
    public string? SaicUser { get; set; }

    /// <summary>
    /// What the car is called: the user's own name for it or else its model, as the app names it
    /// (frontend/src/utils/vehicleLabels.ts).
    /// </summary>
    public string DisplayName => Settings?.Name ?? Model ?? Series ?? Vin;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>JSON blob of capability flags from info/configuration/* MQTT messages.</summary>
    public string? ConfigJson { get; set; }

    public DateTime? LastParkedAt { get; set; }

    /// <summary>
    /// Where the car was when it last parked: the position it is expected to stay at while the
    /// engine is off. Null when the car reported no position then.
    /// </summary>
    public double? ParkedLatitude { get; set; }

    public double? ParkedLongitude { get; set; }

    /// <summary>Walk-away locking, or null when it was never set up for this car.</summary>
    public AutoLockRule? AutoLock { get; set; }

    /// <summary>
    /// SAIC's id for the newest MG app message the Worker has dealt with, pushed or deliberately
    /// not. The gateway publishes its latest message again every time it starts, and this is how
    /// that repeat is told apart from a new message.
    /// </summary>
    public string? LastMessageId { get; set; }

    /// <summary>
    /// How far the Worker has saved this vehicle's trips: every trip starting before this moment
    /// is in the Trips table, and the fixes from here on have not been cut into saved trips yet.
    /// Null until the Worker has run once.
    /// </summary>
    public DateTime? TripsRecordedUntil { get; set; }

    /// <summary>
    /// How far the Worker has compacted this vehicle's telemetry into quarter-hour rows: every row
    /// before this moment is compacted. Null until the first compaction.
    /// </summary>
    public DateTime? TelemetryCompactedUntil { get; set; }

    /// <summary>
    /// The Dutch registration, as <see cref="Helpers.LicensePlate.Normalize"/> writes it, for the
    /// RDW lookup. Neither the gateway nor SAIC reports it, so the user enters it. Kept on the
    /// vehicle rather than in the browser's settings because the Worker looks it up.
    /// </summary>
    public string? LicensePlate { get; set; }

    /// <summary>
    /// Whether the car has a power tailgate, so the boot can be opened and closed remotely rather
    /// than only unlatched, as the user set it. Null while the user never did: then the car's codes
    /// decide (see <see cref="Helpers.VehicleEquipment.HasPowerTailgate"/>), which few cars send,
    /// and the gateway sends the command to any car (one without a power tailgate refuses it).
    /// </summary>
    public bool? HasPowerTailgate { get; set; }

    /// <summary>
    /// Whether the steering wheel heating can be switched remotely, as the user set it. Null while
    /// the user never did: then the car's codes decide (see
    /// <see cref="Helpers.VehicleEquipment.HasSteeringWheelHeating"/>), and a car without the code
    /// keeps the control. The gateway sends the command to any car; one without it refuses.
    /// </summary>
    public bool? HasSteeringWheelHeating { get; set; }

    /// <summary>
    /// Whether the car has a sunroof, as the user set it. Null while the user never did: then the
    /// car's codes decide (see <see cref="Helpers.VehicleEquipment.HasSunroof"/>). Decides whether
    /// the car is drawn with one and whether the status says if it is open.
    /// </summary>
    public bool? HasSunroof { get; set; }

    /// <summary>
    /// The user's settings for this car, or null while none was ever saved: then every value is
    /// the deployment's default. See <see cref="VehicleSettings"/>.
    /// </summary>
    public VehicleSettings? Settings { get; set; }

    public ICollection<TelemetrySnapshot> TelemetrySnapshots { get; set; } = [];
}

public static class VehicleLimits
{
    // SAIC message ids are numbers of about 19 digits; anything past this is not an id.
    public const int MessageIdMaxLength = 64;
}
