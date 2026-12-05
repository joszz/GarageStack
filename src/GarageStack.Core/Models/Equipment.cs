namespace GarageStack.Core.Models;

/// <summary>
/// Equipment the user can say the car has or lacks, which wins over what its configuration codes
/// report: few cars report these, and the gateway sends their commands to any car.
/// </summary>
public enum Equipment
{
    /// <summary>See <see cref="Vehicle.HasPowerTailgate"/>.</summary>
    PowerTailgate,

    /// <summary>See <see cref="Vehicle.HasSteeringWheelHeating"/>.</summary>
    SteeringWheelHeating,
}
