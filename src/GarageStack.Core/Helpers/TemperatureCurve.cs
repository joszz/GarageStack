using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// The temperature in and outside the car over a few days, in even steps of half an hour. The car
/// reports every few seconds on the road and hours apart while it sleeps, so its readings on their own
/// would stretch a drive across a chart and squeeze a night into nothing.
/// </summary>
public static class TemperatureCurve
{
    /// <summary>How much time one point covers.</summary>
    public static readonly TimeSpan Step = TimeSpan.FromMinutes(30);

    /// <summary>The start of the step <paramref name="at"/> falls in.</summary>
    public static DateTime StepStart(DateTime at) => new(at.Ticks - at.Ticks % Step.Ticks, at.Kind);

    /// <summary>
    /// One point per step from the one <paramref name="from"/> falls in up to <paramref name="to"/>
    /// (exclusive), the steps without readings included.
    /// </summary>
    /// <param name="readings">
    /// Oldest first. One from before the first step only serves to check a parked car's 0 against.
    /// </param>
    /// <param name="from">The start of the period.</param>
    /// <param name="to">The end of the period.</param>
    public static IReadOnlyList<TemperaturePoint> Build(IEnumerable<TemperatureReading> readings, DateTime from, DateTime to)
    {
        var first = StepStart(from);
        var outside = new OutsideTemperatureFilter();
        var steps = readings
            .Select(r => r with { ExteriorTemperature = outside.Measured(r.ExteriorTemperature, r.EngineRunning) })
            .Where(r => r.RecordedAt >= first && r.RecordedAt < to)
            .ToLookup(r => StepStart(r.RecordedAt));

        var points = new List<TemperaturePoint>();
        for (var at = first; at < to; at += Step)
            points.Add(new TemperaturePoint(
                at, Mean(steps[at].Select(r => r.InteriorTemperature)), Mean(steps[at].Select(r => r.ExteriorTemperature))));
        return points;
    }

    private static double? Mean(IEnumerable<double?> values) =>
        values.Average() is { } mean ? Math.Round(mean, 1) : null;
}
