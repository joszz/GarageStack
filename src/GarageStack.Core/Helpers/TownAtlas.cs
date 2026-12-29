using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// The towns known so far, for asking which one a position lies in. Built for one request from the
/// saved <see cref="TownArea"/> rows.
/// </summary>
public sealed class TownAtlas
{
    private readonly List<(TownArea Area, IReadOnlyList<double[][]>? Rings)> _areas;
    private readonly ILookup<string, (TownArea Area, IReadOnlyList<double[][]>? Rings)> _byTown;

    public TownAtlas(IEnumerable<TownArea> areas)
    {
        // The smallest first: a town mapped inside another one is the one the car is in.
        _areas = [.. areas
            .Select(a => (a, a.OutlineJson is null ? null : ReadRings(a.OutlineJson)))
            .OrderBy(a => (a.a.MaxLatitude - a.a.MinLatitude) * (a.a.MaxLongitude - a.a.MinLongitude))
            .ThenBy(a => a.a.Id)];
        _byTown = _areas.Where(a => a.Area.IsTown).ToLookup(a => a.Area.TownKey);
    }

    /// <summary>The area a position lies in, a stretch without a town included; null where nobody has asked yet.</summary>
    public TownArea? Find(double latitude, double longitude)
    {
        // A boundary knows better than a box: one drawn round a position just outside a town, or in a
        // county, reaches over what lies next to it. Among boxes, the one asked about nearest by.
        TownArea? box = null;
        var nearest = double.MaxValue;
        foreach (var (area, rings) in _areas)
        {
            if (latitude < area.MinLatitude || latitude > area.MaxLatitude
                || longitude < area.MinLongitude || longitude > area.MaxLongitude) continue;
            if (area.IsBox || rings is null)
            {
                var distance = GeoHelper.Haversine(latitude, longitude, area.Middle.Latitude, area.Middle.Longitude);
                if (distance < nearest) (box, nearest) = (area, distance);
            }
            else if (Contains(rings, latitude, longitude))
            {
                return area;
            }
        }
        return box;
    }

    /// <summary>
    /// The row that stands for a town: the one with its boundary, else its first. Its id is the
    /// town's in the API.
    /// </summary>
    public TownArea? Town(string key) => _byTown[key].Select(a => a.Area).OrderBy(a => a.OutlineJson is null).ThenBy(a => a.Id).FirstOrDefault();

    /// <summary>The town whose rows include the one with this id.</summary>
    public TownArea? Town(int id) =>
        _areas.FirstOrDefault(a => a.Area.Id == id).Area is { IsTown: true } area ? Town(area.TownKey) : null;

    /// <summary>The town's boundary, or null when the map has none.</summary>
    public IReadOnlyList<double[][]>? Outline(string key) => _byTown[key].Select(a => a.Rings).FirstOrDefault(r => r is not null);

    /// <summary>Whether the town is by the sea, once any of its rows says so.</summary>
    public bool IsCoastal(string key) => _byTown[key].Any(a => a.Area.IsCoastal == true);

    public static IReadOnlyList<double[][]>? ReadRings(string json) =>
        SafeJson.TryDeserialize<double[][][]>(json) is { Length: > 0 } rings ? rings : null;

    // A position inside an odd number of rings is inside the town: a hole takes it out again, an
    // island puts it back in.
    private static bool Contains(IReadOnlyList<double[][]> rings, double latitude, double longitude)
    {
        var inside = false;
        foreach (var ring in rings)
        {
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                var (aLat, aLon, bLat, bLon) = (ring[i][0], ring[i][1], ring[j][0], ring[j][1]);
                if (aLat > latitude != bLat > latitude
                    && longitude < (bLon - aLon) * (latitude - aLat) / (bLat - aLat) + aLon)
                    inside = !inside;
            }
        }
        return inside;
    }
}
