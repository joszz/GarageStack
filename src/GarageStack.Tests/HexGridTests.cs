using GarageStack.Core.Helpers;

namespace GarageStack.Tests;

public class HexGridTests
{
    [Theory]
    [InlineData(-23.5, -46.6)]
    [InlineData(52.37, 4.9)]
    [InlineData(64.1, -21.9)]
    [InlineData(-33.87, 151.2)]
    [InlineData(1.35, 103.8)]
    public void ACell_IsAboutASquareKilometre_WhereverTheCarLives(double latitude, double longitude)
    {
        var grid = new HexGrid(HexGrid.LatitudeFor(latitude));
        // Counted: how many cells a square of about 20 by 20 km holds.
        var cells = new HashSet<HexCell>();
        var (dLat, dLon) = (20 / 111.2, 20 / (111.2 * Math.Cos(latitude * Math.PI / 180)));
        for (var i = 0; i < 200; i++)
            for (var j = 0; j < 200; j++)
                cells.Add(grid.CellOf(latitude + dLat * i / 200, longitude + dLon * j / 200));

        // The cells the edges cut count whole, which makes it a little over 400.
        Assert.InRange(cells.Count, 330, 540);
    }

    [Theory]
    [InlineData(-23.5, -46.6)]
    [InlineData(52.37, 4.9)]
    [InlineData(-33.87, 151.2)]
    public void TheCentreOfACell_IsInThatCell_AndItsNumberReadsBack(double latitude, double longitude)
    {
        var grid = new HexGrid(HexGrid.LatitudeFor(latitude));
        var cell = grid.CellOf(latitude, longitude);
        var centre = grid.CentreOf(cell);

        Assert.Equal(cell, grid.CellOf(centre.Latitude, centre.Longitude));
        Assert.Equal(cell, HexCell.Unpack(cell.Pack()));
        Assert.True(GeoHelper.Haversine(latitude, longitude, centre.Latitude, centre.Longitude) < 0.8);
    }

    [Fact]
    public void TheCellsAlongALine_TouchEachOther()
    {
        var grid = new HexGrid(50);
        // Four kilometres between two fixes, as on a motorway.
        var cells = grid.CellsAlong([(52.0, 5.0), (52.03, 5.03)]);

        Assert.True(cells.Count >= 4);
        for (var i = 1; i < cells.Count; i++)
        {
            var (dq, dr) = (cells[i].Q - cells[i - 1].Q, cells[i].R - cells[i - 1].R);
            Assert.True(Math.Max(Math.Abs(dq), Math.Max(Math.Abs(dr), Math.Abs(dq + dr))) == 1);
        }
    }

    [Fact]
    public void AStretchTheCarDidNotReport_IsNotExplored()
    {
        var grid = new HexGrid(50);

        // About 22 km apart: only where it was seen counts.
        Assert.Equal(2, grid.CellsAlong([(52.0, 5.0), (52.2, 5.0)]).Count);
    }

    // The same positions as hexGrid.spec.ts in the frontend, which draws what this counts.
    [Theory]
    [InlineData(50, 52.3676, 4.9041, -2045, 4743)]
    [InlineData(-20, -23.2200, -44.7150, -3010, -2685)]
    public void TheFrontendDrawsTheSameCells(int gridLatitude, double latitude, double longitude, int q, int r)
    {
        Assert.Equal(new HexCell(q, r), new HexGrid(gridLatitude).CellOf(latitude, longitude));
    }
}

public class DaylightTests
{
    [Theory]
    // Amsterdam in winter: the sun sets around 16:30 (15:30 UTC) and rises around 08:50.
    [InlineData(52.37, 4.9, "2026-12-21T15:15:00Z", false)]
    [InlineData(52.37, 4.9, "2026-12-21T15:45:00Z", true)]
    [InlineData(52.37, 4.9, "2026-12-21T07:30:00Z", true)]
    // The same evening in São Paulo, where it is summer: sunset around 18:53 (21:53 UTC).
    [InlineData(-23.55, -46.63, "2026-12-21T21:30:00Z", false)]
    [InlineData(-23.55, -46.63, "2026-12-21T22:15:00Z", true)]
    // Midnight sun in Tromsø, polar night in December.
    [InlineData(69.65, 18.96, "2026-06-21T23:00:00Z", false)]
    [InlineData(69.65, 18.96, "2026-12-21T11:00:00Z", true)]
    public void TheSun_SetsWhereAndWhenItDoes(double latitude, double longitude, string utc, bool dark)
    {
        Assert.Equal(dark, Daylight.IsDark(latitude, longitude, DateTime.Parse(utc, null, System.Globalization.DateTimeStyles.AdjustToUniversal)));
    }
}

public class LineSimplifierTests
{
    [Fact]
    public void ALine_KeepsItsEndsAndItsCorners()
    {
        // North for a hundred points, then east for a hundred: the corner says it all.
        List<(double Latitude, double Longitude)> line =
            [.. Enumerable.Range(0, 100).Select(i => (i / 1000.0, 0.0)), .. Enumerable.Range(0, 100).Select(i => (0.1, i / 1000.0))];

        var simple = LineSimplifier.ToAtMost(line, 3);

        Assert.Equal([line[0], (0.1, 0.0), line[^1]], simple);
        Assert.Same(line, LineSimplifier.ToAtMost(line, 200));
    }
}
