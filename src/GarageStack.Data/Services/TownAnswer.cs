using System.Text.Json;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Data.Services;

/// <summary>
/// Reads a town out of Nominatim's answer about a position. What a country calls a town, how it
/// files its regions and whether a town has a boundary on the map differ all over the world, so
/// every part may be missing: a town without a boundary is known by a box around the position.
/// </summary>
public static class TownAnswer
{
    // The box a position without a boundary of its own stands for, each way: about 1.5 km in a town
    // whose simplified boundary just leaves the position out, about 5 km where a town is only a
    // point, or a county or nothing at all answers.
    private const double NearDegrees = 0.0135;
    private const double WideDegrees = 0.045;

    private const int MaxOutlinePoints = 400;
    private const int MaxRings = 12;

    // A car drives through a town, a village or a municipality, whichever the country maps.
    private static readonly string[] TownKeys = ["city", "town", "village", "hamlet", "municipality"];

    // Where the open country belongs to no town, the county it is in: England's, for one.
    private const string CountyKey = "county";

    private static readonly string[] RegionKeys = ["state", "province", "state_district", "region"];

    /// <summary>
    /// The areas an answer is worth: the town by its boundary, and a box around the position where
    /// that boundary does not hold it; one area that is no town where the map knows none.
    /// </summary>
    public static IReadOnlyList<TownArea> Read(
        IReadOnlyDictionary<string, string>? address, string? objectName, string? objectId, JsonElement? geoJson,
        double latitude, double longitude, DateTime now)
    {
        string? Tag(string key) => address?.GetValueOrDefault(key)?.Trim() is { Length: > 0 } value ? value : null;

        var town = TownKeys.Select(Tag).FirstOrDefault(v => v is not null);
        var name = town ?? Tag(CountyKey);
        if (name is null) return [Nowhere(latitude, longitude, now)];

        name = name.Truncate(WorldLimits.NameMaxLength)!;
        var country = Tag("country_code")?.ToUpperInvariant().Truncate(WorldLimits.CodeMaxLength);
        // BR-RJ, GB-ENG, NL-NH: the part after the country's own code.
        var iso = Tag("ISO3166-2-lvl4");
        var regionCode = iso is not null && iso.IndexOf('-') is var dash and >= 0 && dash + 1 < iso.Length
            ? iso[(dash + 1)..].Truncate(WorldLimits.CodeMaxLength)
            : null;
        var region = RegionKeys.Select(Tag).FirstOrDefault(v => v is not null)?.Truncate(WorldLimits.NameMaxLength);

        // Only the town's own boundary draws the town: in a big city the answer may be a quarter of it.
        var rings = string.Equals(objectName?.Trim(), town ?? name, StringComparison.OrdinalIgnoreCase) ? Rings(geoJson) : null;

        TownArea Area(IReadOnlyList<double[][]>? outline, bool isBox) => new()
        {
            TownKey = TownArea.KeyOf(name, region, regionCode, country, rings is null ? null : objectId),
            Name = name,
            Region = region,
            RegionCode = regionCode,
            CountryCode = country,
            OutlineJson = outline is null ? null : JsonSerializer.Serialize(outline),
            IsBox = isBox,
            FetchedAt = now,
        };

        // A county's boundary holds towns of its own, so it draws the county on its stamp but does
        // not speak for all of it.
        if (rings is null || town is null)
        {
            var around = Area(rings, isBox: true);
            SetBox(around, latitude, longitude, WideDegrees);
            return [around];
        }

        var whole = Area(rings, isBox: false);
        var points = rings.SelectMany(r => r).ToList();
        (whole.MinLatitude, whole.MaxLatitude) = (points.Min(p => p[0]), points.Max(p => p[0]));
        (whole.MinLongitude, whole.MaxLongitude) = (points.Min(p => p[1]), points.Max(p => p[1]));
        if (new TownAtlas([whole]).Find(latitude, longitude) is not null) return [whole];

        // The simplified boundary just leaves this position out: it is in the town all the same.
        return [whole, Beside(whole, latitude, longitude)];
    }

    /// <summary>A small box round a position in <paramref name="town"/> that its boundary leaves out.</summary>
    public static TownArea Beside(TownArea town, double latitude, double longitude)
    {
        var near = new TownArea
        {
            TownKey = town.TownKey,
            Name = town.Name,
            Region = town.Region,
            RegionCode = town.RegionCode,
            CountryCode = town.CountryCode,
            IsBox = true,
            FetchedAt = town.FetchedAt,
        };
        SetBox(near, latitude, longitude, NearDegrees);
        return near;
    }

    private static TownArea Nowhere(double latitude, double longitude, DateTime now)
    {
        var area = new TownArea { IsBox = true, FetchedAt = now, ExpiresAt = now + GeocodeDefaults.Ttl };
        SetBox(area, latitude, longitude, WideDegrees);
        return area;
    }

    private static void SetBox(TownArea area, double latitude, double longitude, double degrees)
    {
        var wide = degrees / Math.Max(0.1, Math.Cos(latitude * Math.PI / 180));
        (area.MinLatitude, area.MaxLatitude) = (latitude - degrees, latitude + degrees);
        (area.MinLongitude, area.MaxLongitude) = (longitude - wide, longitude + wide);
    }

    // GeoJSON positions are longitude first; the rest of GarageStack puts latitude first.
    private static IReadOnlyList<double[][]>? Rings(JsonElement? geoJson)
    {
        try
        {
            return ReadRings(geoJson);
        }
        // Another shape than GeoJSON's: the town is known all the same, only not by its boundary.
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private static IReadOnlyList<double[][]>? ReadRings(JsonElement? geoJson)
    {
        if (geoJson is not { ValueKind: JsonValueKind.Object } json
            || !json.TryGetProperty("type", out var type) || !json.TryGetProperty("coordinates", out var coordinates)) return null;

        IEnumerable<JsonElement> rings = type.GetString() switch
        {
            "Polygon" => coordinates.EnumerateArray(),
            "MultiPolygon" => coordinates.EnumerateArray().SelectMany(p => p.EnumerateArray()),
            _ => [],
        };
        var read = rings
            .Select(ring => ring.EnumerateArray().Select(p => (Latitude: p[1].GetDouble(), Longitude: p[0].GetDouble())).ToList())
            .Where(ring => ring.Count >= 4)
            .OrderByDescending(ring => (ring.Max(p => p.Latitude) - ring.Min(p => p.Latitude)) * (ring.Max(p => p.Longitude) - ring.Min(p => p.Longitude)))
            .Take(MaxRings)
            .Select(ring => Simplify(ring).Select(p => new[] { Math.Round(p.Latitude, 4), Math.Round(p.Longitude, 4) }).ToArray())
            .ToList();
        return read.Count == 0 ? null : read;
    }

    // A ring starts and ends at the same point, which leaves no line to measure the rest from: its
    // two halves are simplified on their own.
    private static IEnumerable<(double Latitude, double Longitude)> Simplify(List<(double Latitude, double Longitude)> ring)
    {
        if (ring.Count <= MaxOutlinePoints) return ring;
        var middle = ring.Count / 2;
        return LineSimplifier.ToAtMost(ring[..(middle + 1)], MaxOutlinePoints / 2)
            .Concat(LineSimplifier.ToAtMost(ring[middle..], MaxOutlinePoints / 2).Skip(1));
    }
}
