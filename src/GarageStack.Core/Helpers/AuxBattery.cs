using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Tells a low 12V battery from one that dipped. The voltage comes in tenths and is measured while
/// the car's electronics are awake and drawing from it, so a single reading can sit a tenth or more
/// under where the battery rests. The low-12V alert and the dashboard's card both go by this.
/// </summary>
public static class AuxBattery
{
    /// <summary>
    /// The voltage the battery did not rise above for the last <see cref="ParkedProblem.MinimumDuration"/>:
    /// the highest reading from the newest back to one at least that much older. It is below a
    /// warning level exactly when every one of those readings is. Null while the readings do not
    /// reach back that far. A poll without a voltage says nothing and is skipped.
    /// </summary>
    /// <param name="newestFirst">The car's 12V readings, newest first.</param>
    public static double? SustainedVoltage(IEnumerable<AuxBatteryReading> newestFirst)
    {
        DateTime? latest = null;
        var highest = double.MinValue;
        foreach (var reading in newestFirst)
        {
            if (reading.Voltage is not { } voltage) continue;

            latest ??= reading.ArrivedAt;
            highest = Math.Max(highest, voltage);
            if (latest - reading.ArrivedAt >= ParkedProblem.MinimumDuration) return highest;
        }

        return null;
    }
}
