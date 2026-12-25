namespace GarageStack.Core.Models;

/// <summary>
/// Equipment the user can say the car has or lacks, which wins over what its configuration codes
/// report: some cars leave a code out, and the gateway sends the commands to any car.
/// </summary>
public enum Equipment
{
    /// <summary>See <see cref="Vehicle.HasPowerTailgate"/>.</summary>
    PowerTailgate,

    /// <summary>See <see cref="Vehicle.HasSteeringWheelHeating"/>.</summary>
    SteeringWheelHeating,

    /// <summary>See <see cref="Vehicle.HasSunroof"/>.</summary>
    Sunroof,
}
