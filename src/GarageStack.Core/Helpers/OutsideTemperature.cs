using System.Linq.Expressions;
using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Tells a measured outside temperature from the 0 some cars send while parked without having measured
/// one. An MG4 EV Urban does so in almost half of its parked polls, at 35 degrees too, and never while
/// it is switched on. So a 0 from a car that is switched on is a reading, and one from a parked car only
/// when the last reading before it was cold enough to have come down to it.
/// </summary>
public static class OutsideTemperature
{
    /// <summary>
    /// The last reading, in degrees Celsius, from which a parked car's 0 is no longer believed. A real 0
    /// turned down by it is no loss: the reading a degree further says the same.
    /// </summary>
    public const double WarmestBeforeZero = 10;

    /// <summary>The snapshots whose outside temperature stands by itself: any but a parked car's 0.</summary>
    public static readonly Expression<Func<TelemetrySnapshot, bool>> StandsByItself =
        s => s.ExteriorTemperature != null && (s.ExteriorTemperature != 0 || s.EngineRunning == true);

    /// <summary>Whether this is a 0 from a car that is not switched on, which may stand for no reading.</summary>
    public static bool IsParkedZero(double? celsius, bool? engineRunning) => celsius == 0 && engineRunning != true;

    /// <summary>
    /// Whether a parked car's 0 was measured, given the last temperature before it that stands by
    /// itself. Without one there is nothing to believe it on.
    /// </summary>
    public static bool IsMeasuredZero(double? lastBefore) => lastBefore < WarmestBeforeZero;

    /// <summary>
    /// The newest outside temperature in <paramref name="rows"/>, which are oldest first. A parked car's
    /// 0 gives way to the last one before it that stands by itself, unless that was cold enough to
    /// believe the 0. With none before it, the 0 stays as the car sent it.
    /// </summary>
    public static double? Newest(IReadOnlyList<TelemetrySnapshot> rows)
    {
        var newest = rows.LastOrDefault(r => r.ExteriorTemperature != null);
        if (newest is null || !IsParkedZero(newest.ExteriorTemperature, newest.EngineRunning))
            return newest?.ExteriorTemperature;

        var before = rows.LastOrDefault(r =>
            r.ExteriorTemperature != null && !IsParkedZero(r.ExteriorTemperature, r.EngineRunning));
        return before is null || IsMeasuredZero(before.ExteriorTemperature)
            ? newest.ExteriorTemperature
            : before.ExteriorTemperature;
    }
}
