using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// What the runs of a favourite route add up to: how long it usually takes, the fastest and slowest
/// run, the usual distance, and the day counter over the runs that report it, which the app turns
/// into kWh or litres per distance as the trip log does. Typical is the median, so one drive stuck
/// in a jam does not move it. Every figure is null without runs.
/// </summary>
public sealed record RouteRunSummary(
    int Runs,
    int? TypicalSeconds,
    int? FastestSeconds,
    int? SlowestSeconds,
    long? FastestTripId,
    long? SlowestTripId,
    double? TypicalDistanceKm,
    // The counter's rise over the runs that report it (Trip.CounterUsed), and their distance.
    double? CounterUsed,
    double? CounterDistanceKm,
    DateTime? LastRunAt)
{
    public static RouteRunSummary From(IReadOnlyCollection<TripLogEntry> runs)
    {
        if (runs.Count == 0) return new(0, null, null, null, null, null, null, null, null, null);

        var bySpeed = runs.OrderBy(Seconds).ThenBy(r => r.StartedAt).ToList();
        var counted = runs.Where(r => r.CounterUsed is not null).ToList();

        return new(
            Runs: runs.Count,
            TypicalSeconds: (int)Math.Round(Median([.. runs.Select(r => (double)Seconds(r))])),
            FastestSeconds: Seconds(bySpeed[0]),
            SlowestSeconds: Seconds(bySpeed[^1]),
            FastestTripId: bySpeed[0].Id,
            SlowestTripId: bySpeed[^1].Id,
            TypicalDistanceKm: Median([.. runs.Select(LoggedDistanceKm)]),
            CounterUsed: counted.Count == 0 ? null : counted.Sum(r => r.CounterUsed!.Value),
            CounterDistanceKm: counted.Count == 0 ? null : counted.Sum(LoggedDistanceKm),
            LastRunAt: runs.Max(r => r.StartedAt));
    }

    /// <summary>
    /// The distance a trip counts for: the odometer's when it has both readings, since GPS fixes cut
    /// every corner, and the distance along the fixes otherwise. The trip log works it out the same.
    /// </summary>
    public static double LoggedDistanceKm(TripLogEntry trip) =>
        trip is { OdometerStartKm: { } start, OdometerEndKm: { } end } && end >= start ? end - start : trip.DistanceKm;

    private static int Seconds(TripLogEntry trip) => (int)Math.Max(0, (trip.EndedAt - trip.StartedAt).TotalSeconds);

    /// <summary>The middle value of a list that is not empty. Sorts the list.</summary>
    internal static double Median(List<double> values)
    {
        values.Sort();
        var middle = values.Count / 2;
        return values.Count % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
    }
}
