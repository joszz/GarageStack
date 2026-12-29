namespace GarageStack.Core.Helpers;

/// <summary>Draws a line with fewer points, keeping its shape (Douglas-Peucker).</summary>
public static class LineSimplifier
{
    /// <summary>
    /// The line in at most <paramref name="maxPoints"/> points: its first and last always, and of
    /// the rest those that stand out most.
    /// </summary>
    public static IReadOnlyList<(double Latitude, double Longitude)> ToAtMost(
        IReadOnlyList<(double Latitude, double Longitude)> line, int maxPoints)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPoints, 2);
        if (line.Count <= maxPoints) return line;

        // The point furthest off the straight line between two kept ones is kept next, until the
        // budget is spent: the same points Douglas-Peucker keeps, without guessing a tolerance.
        var kept = new SortedSet<int> { 0, line.Count - 1 };
        var queue = new PriorityQueue<(int From, int To, int Furthest), double>();

        void Enqueue(int from, int to)
        {
            var (furthest, distance) = (-1, 0.0);
            for (var i = from + 1; i < to; i++)
            {
                var d = DistanceToSegment(line[i], line[from], line[to]);
                if (d > distance) (furthest, distance) = (i, d);
            }
            if (furthest >= 0) queue.Enqueue((from, to, furthest), -distance);
        }

        Enqueue(0, line.Count - 1);
        while (kept.Count < maxPoints && queue.TryDequeue(out var widest, out _))
        {
            kept.Add(widest.Furthest);
            Enqueue(widest.From, widest.Furthest);
            Enqueue(widest.Furthest, widest.To);
        }
        return [.. kept.Select(i => line[i])];
    }

    // In degrees, with a degree of longitude shortened to what it covers at this latitude.
    private static double DistanceToSegment(
        (double Latitude, double Longitude) p, (double Latitude, double Longitude) a, (double Latitude, double Longitude) b)
    {
        var scale = Math.Cos(p.Latitude * Math.PI / 180);
        var (px, py) = ((p.Longitude - a.Longitude) * scale, p.Latitude - a.Latitude);
        var (bx, by) = ((b.Longitude - a.Longitude) * scale, b.Latitude - a.Latitude);
        var length = bx * bx + by * by;
        var along = length == 0 ? 0 : Math.Clamp((px * bx + py * by) / length, 0, 1);
        var (dx, dy) = (px - along * bx, py - along * by);
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
