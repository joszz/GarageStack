namespace GarageStack.Core.Helpers;

/// <summary>
/// Reads a run of outside temperatures, oldest first, past the 0 a parked car may send without having
/// measured one (<see cref="OutsideTemperature"/>). It keeps the last reading that stands by itself,
/// which such a 0 is checked against, so feed it the one from before the run as well.
/// </summary>
public sealed class OutsideTemperatureFilter
{
    private double? _last;

    /// <summary>The next reading's temperature in degrees Celsius, or null when the car did not measure it.</summary>
    public double? Measured(double? celsius, bool? engineRunning)
    {
        if (OutsideTemperature.IsParkedZero(celsius, engineRunning))
            return OutsideTemperature.IsMeasuredZero(_last) ? celsius : null;
        _last = celsius ?? _last;
        return celsius;
    }
}
