namespace GarageStack.Core.Helpers;

/// <summary>One hexagon of a <see cref="HexGrid"/>, by its column (Q) and row (R) in axial coordinates.</summary>
public readonly record struct HexCell(int Q, int R)
{
    /// <summary>The cell as one number, as the database keeps it.</summary>
    public long Pack() => ((long)Q << 32) | (uint)R;

    public static HexCell Unpack(long packed) => new((int)(packed >> 32), unchecked((int)packed));
}

/// <summary>
/// The hexagons My world divides the map into, about 1 km² each. They are laid out on the web
/// Mercator plane every map tile uses, so they come out regular on screen, and sized for one
/// latitude: a cell far north or south of it covers a little less or more ground. Each car's grid
/// goes by where the car started (<see cref="LatitudeFor"/>), so its own hexagons are true to size
/// wherever in the world it lives. frontend/src/utils/hexGrid.ts holds the same sums for drawing;
/// change both together.
/// </summary>
public sealed class HexGrid
{
    private const double EarthRadiusM = 6_378_137;
    private const double MaxMercatorLatitude = 85.05;

    // The side of a hexagon that covers 1 km²: area = 3√3/2 × side².
    private static readonly double GroundSideM = Math.Sqrt(2_000_000 / (3 * Math.Sqrt(3)));

    /// <summary>
    /// A jump longer than this between two fixes is the car having stopped reporting, not a stretch
    /// it is known to have driven: the hexagons under it stay undiscovered, as the heatmap leaves it cold.
    /// </summary>
    public const double MaxGapKm = 5;

    private readonly double _sideM;

    public HexGrid(int latitude)
    {
        Latitude = latitude;
        _sideM = GroundSideM / Math.Cos(latitude * Math.PI / 180);
    }

    /// <summary>The latitude the cells are 1 km² at.</summary>
    public int Latitude { get; }

    /// <summary>
    /// The grid latitude for a car that starts at <paramref name="latitude"/>: the nearest five
    /// degrees, so a corrected first trip does not move every hexagon the car has been in.
    /// </summary>
    public static int LatitudeFor(double latitude) =>
        Math.Clamp((int)Math.Round(latitude / 5, MidpointRounding.AwayFromZero) * 5, -70, 70);

    public HexCell CellOf(double latitude, double longitude)
    {
        var (x, y) = Project(latitude, longitude);
        return CellAt(x, y);
    }

    /// <summary>The middle of a cell.</summary>
    public (double Latitude, double Longitude) CentreOf(HexCell cell)
    {
        var x = _sideM * Math.Sqrt(3) * (cell.Q + cell.R / 2.0);
        var y = _sideM * 1.5 * cell.R;
        return (
            (2 * Math.Atan(Math.Exp(y / EarthRadiusM)) - Math.PI / 2) * 180 / Math.PI,
            x / EarthRadiusM * 180 / Math.PI);
    }

    /// <summary>Every cell a line of positions runs through, each once, in the order it is reached.</summary>
    public IReadOnlyList<HexCell> CellsAlong(IReadOnlyList<(double Latitude, double Longitude)> line)
    {
        var seen = new HashSet<HexCell>();
        var cells = new List<HexCell>();

        void Reach(HexCell cell)
        {
            if (seen.Add(cell)) cells.Add(cell);
        }

        for (var i = 0; i < line.Count; i++)
        {
            Reach(CellOf(line[i].Latitude, line[i].Longitude));
            if (i + 1 == line.Count) break;
            // Across the 180° meridian the plane has its edge: the line between would run round the world.
            if (Math.Abs(line[i].Longitude - line[i + 1].Longitude) > 180) continue;
            if (GeoHelper.Haversine(line[i].Latitude, line[i].Longitude, line[i + 1].Latitude, line[i + 1].Longitude) > MaxGapKm)
                continue;

            var (x1, y1) = Project(line[i].Latitude, line[i].Longitude);
            var (x2, y2) = Project(line[i + 1].Latitude, line[i + 1].Longitude);
            // Steps of a quarter side: short enough that a line cannot step over a corner it cuts
            // by more than a few dozen metres.
            var steps = (int)Math.Ceiling(Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1)) / (_sideM / 4));
            for (var step = 1; step < steps; step++)
                Reach(CellAt(x1 + (x2 - x1) * step / steps, y1 + (y2 - y1) * step / steps));
        }

        return cells;
    }

    private static (double X, double Y) Project(double latitude, double longitude)
    {
        var lat = Math.Clamp(latitude, -MaxMercatorLatitude, MaxMercatorLatitude) * Math.PI / 180;
        return (EarthRadiusM * longitude * Math.PI / 180, EarthRadiusM * Math.Log(Math.Tan(Math.PI / 4 + lat / 2)));
    }

    private HexCell CellAt(double x, double y)
    {
        var q = (Math.Sqrt(3) / 3 * x - y / 3) / _sideM;
        var r = 2.0 / 3 * y / _sideM;
        // Cube rounding: round all three axes, then put the one that moved most back on the plane.
        var s = -q - r;
        var (rq, rr, rs) = (Math.Round(q), Math.Round(r), Math.Round(s));
        var (dq, dr, ds) = (Math.Abs(rq - q), Math.Abs(rr - r), Math.Abs(rs - s));
        if (dq > dr && dq > ds) rq = -rr - rs;
        else if (dr > ds) rr = -rq - rs;
        return new((int)rq, (int)rr);
    }
}
