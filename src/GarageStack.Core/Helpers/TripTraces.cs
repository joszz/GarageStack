using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>Reads off a trip's fixes what My world keeps of it (<see cref="TripTrace"/>).</summary>
public static class TripTraces
{
    // Raised when what a trace holds changes, so every one is worked out again.
    private const int Version = 1;

    /// <summary>
    /// A fingerprint of a trip on a grid. An edited route, a phone's points or a join moves an end,
    /// the distance or the time of one of them, so a trace whose stamp still matches is up to date.
    /// </summary>
    public static string StampOf(TripLogEntry trip, HexGrid grid)
    {
        var text = string.Create(CultureInfo.InvariantCulture,
            $"{Version}|{grid.Latitude}|{trip.StartedAt.Ticks}|{trip.EndedAt.Ticks}|{trip.DistanceKm:R}|{trip.StartLatitude:R}|{trip.StartLongitude:R}|{trip.EndLatitude:R}|{trip.EndLongitude:R}|{trip.PhoneFusionAt?.Ticks}|{trip.IsEdited}|{trip.IsUnseen}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..WorldLimits.StampLength];
    }

    /// <summary>
    /// The trace of <paramref name="trip"/>. A trip nobody saw (<see cref="TripLogEntry.IsUnseen"/>)
    /// is a straight line between two places the car stood, so only those two count as been in.
    /// Without readable <paramref name="points"/> the two ends are all there is too.
    /// </summary>
    public static TripTrace Build(
        int vehicleId, TripLogEntry trip, HexGrid grid, IReadOnlyList<TripPoint>? points, IReadOnlyList<ElevationReading> elevations)
    {
        IReadOnlyList<(double Latitude, double Longitude)> ends =
            [(trip.StartLatitude, trip.StartLongitude), (trip.EndLatitude, trip.EndLongitude)];
        var line = points is { Count: > 1 } ? [.. points.Select(p => (p.Latitude, p.Longitude))] : ends;

        IEnumerable<HexCell> cells = trip.IsUnseen || points is not { Count: > 1 }
            ? ends.Select(p => grid.CellOf(p.Latitude, p.Longitude)).Distinct()
            : grid.CellsAlong(line);
        var heights = Steady([.. elevations.Select(e => e.ElevationM).Where(m => m != 0 && ElevationReading.IsPlausible(m))]);

        return new TripTrace
        {
            VehicleId = vehicleId,
            TripId = trip.Id,
            Stamp = StampOf(trip, grid),
            Cells = [.. cells.Select(c => c.Pack())],
            LowestM = heights.Count > 0 ? heights.Min() : null,
            HighestM = heights.Count > 0 ? heights.Max() : null,
            DarkShare = points is { Count: > 0 }
                ? points.Count(p => Daylight.IsDark(p.Latitude, p.Longitude, p.RecordedAt)) / (double)points.Count
                : 0,
            Route = [.. LineSimplifier.ToAtMost(line, WorldLimits.RoutePoints)
                .SelectMany(p => new[] { Math.Round(p.Latitude, 5), Math.Round(p.Longitude, 5) })],
        };
    }

    // GPS height jumps for a single fix now and then, under a bridge or between tall buildings: the
    // middle one of every three neighbours leaves such a jump out.
    private static List<double> Steady(IReadOnlyList<double> heights)
    {
        if (heights.Count < 3) return [];
        var steady = new List<double>(heights.Count - 2);
        for (var i = 1; i + 1 < heights.Count; i++)
        {
            var (a, b, c) = (heights[i - 1], heights[i], heights[i + 1]);
            steady.Add(Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), c)));
        }
        return steady;
    }
}
