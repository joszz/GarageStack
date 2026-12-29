using System.Text.Json;
using System.Text.Json.Serialization;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using Microsoft.Extensions.Logging;

namespace GarageStack.Data.Services;

public sealed class OverpassApiClient(
    IHttpClientFactory httpClientFactory,
    OverpassOptions options,
    ILogger<OverpassApiClient> logger)
{
    public const string HttpClientName = "overpass";

    // The places of one tile: well under a MB in a city, and a self-hosted instance could send anything.
    private const long MaxResponseBytes = 16 * 1024 * 1024;

    private const int MaxCoastPolygonPoints = 80;

    // Singleton-level gate: serializes all Overpass requests so we never fire two in parallel.
    private readonly UpstreamRateGate _gate = new();

    // Background (Worker): polite interval + long 429 backoff.
    private static readonly TimeSpan BackgroundMinInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan BackgroundRetryAfter429 = TimeSpan.FromSeconds(180);

    // Foreground (API on-demand): moderate interval reduces burst rate; gate acquisition
    // has a hard timeout so the HTTP request never blocks the user for more than
    // ForegroundGateTimeout per tile. After a 429 a short backoff is applied so the
    // same rate-limited tile is not immediately retried on every subsequent pan.
    private static readonly TimeSpan ForegroundMinInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ForegroundGateTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ForegroundRetryAfter429 = TimeSpan.FromSeconds(30);

    private const string FuelQuery =
        "[out:json][timeout:30];(node[\"amenity\"=\"fuel\"]{bbox};way[\"amenity\"=\"fuel\"]{bbox};);out center;";
    private const string ServiceAreaQuery =
        "[out:json][timeout:30];(node[\"highway\"=\"services\"]{bbox};way[\"highway\"=\"services\"]{bbox};);out center;";
    // Cameras are mapped as nodes, including the ones an average-speed "enforcement" relation
    // ties together, so the nodes alone cover the layer and no way lookup is needed.
    private const string SpeedCameraQuery =
        "[out:json][timeout:30];node[\"highway\"=\"speed_camera\"]{bbox};out;";
    // A city tile holds thousands of small lots, a supermarket's and a block's, which would bury
    // the map and say nothing a driver looks a car park up for. So only the car parks someone goes
    // looking for: multi-storey and underground ones, park and ride, and lots with a name; none
    // that is closed to the public.
    private const string ParkingQuery =
        "[out:json][timeout:30];(" +
        "nw[\"amenity\"=\"parking\"][\"parking\"~\"^(multi-storey|underground)$\"][\"access\"!~\"^(private|no)$\"]{bbox};" +
        "nw[\"amenity\"=\"parking\"][\"park_ride\"~\"^(yes|bus|train|tram|metro)$\"][\"access\"!~\"^(private|no)$\"]{bbox};" +
        "nw[\"amenity\"=\"parking\"][\"name\"][\"access\"!~\"^(private|no)$\"]{bbox};" +
        ");out center;";
    private const string CarWashQuery =
        "[out:json][timeout:30];nw[\"amenity\"=\"car_wash\"]{bbox};out center;";
    // An air pump is mapped as a point of its own, or as a tag on the fuel station it stands at.
    private const string CompressedAirQuery =
        "[out:json][timeout:30];(nw[\"amenity\"=\"compressed_air\"]{bbox};" +
        "nw[\"amenity\"=\"fuel\"][\"compressed_air\"=\"yes\"]{bbox};);out center;";
    private const string CarRepairQuery =
        "[out:json][timeout:30];(nw[\"shop\"=\"car_repair\"]{bbox};nw[\"shop\"=\"tyres\"]{bbox};);out center;";

    /// <summary>
    /// Whether this deployment serves <paramref name="poiType"/> at all. Only the speed camera
    /// layer can be switched off (<see cref="OverpassOptions.SpeedCamerasEnabled"/>), for the
    /// jurisdictions that restrict pointing a driver at camera positions; the other layers are
    /// always served. Both the on-demand endpoint and the Worker's pre-caching ask, so a layer
    /// that is off costs no Overpass request either.
    /// </summary>
    public bool IsTypeEnabled(string poiType) =>
        poiType != PoiTypePolicy.SpeedCamera || options.SpeedCamerasEnabled;

    private static string QueryFor(string poiType) => poiType switch
    {
        PoiTypePolicy.Fuel => FuelQuery,
        PoiTypePolicy.ServiceArea => ServiceAreaQuery,
        PoiTypePolicy.SpeedCamera => SpeedCameraQuery,
        PoiTypePolicy.Parking => ParkingQuery,
        PoiTypePolicy.CarWash => CarWashQuery,
        PoiTypePolicy.CompressedAir => CompressedAirQuery,
        PoiTypePolicy.CarRepair => CarRepairQuery,
        _ => throw new ArgumentOutOfRangeException(nameof(poiType), poiType, "Not an Overpass POI type"),
    };

    /// <summary>
    /// Foreground (on-demand API) fetch: fails fast and returns null when Overpass is in a
    /// backoff window or the gate is held by the Worker, so the caller serves whatever is
    /// already cached. Callers must skip UpsertTileAsync on null so the tile is not cached as empty.
    /// </summary>
    public Task<IReadOnlyList<PoiItem>?> FetchAsync(string poiType, int cellLat, int cellLng, CancellationToken ct = default)
        => FetchTileAsync(poiType, cellLat, cellLng, foreground: true, ct);

    /// <summary>
    /// Background (Worker pre-caching) fetch: waits indefinitely for the gate, honours the full
    /// 429 backoff window, and throws on rate limit so the Worker can retry the tile later.
    /// </summary>
    public async Task<IReadOnlyList<PoiItem>> FetchBackgroundAsync(string poiType, int cellLat, int cellLng, CancellationToken ct = default)
        => (await FetchTileAsync(poiType, cellLat, cellLng, foreground: false, ct))!;

    private async Task<IReadOnlyList<PoiItem>?> FetchTileAsync(
        string poiType, int cellLat, int cellLng, bool foreground, CancellationToken ct)
    {
        var query = QueryFor(poiType).Replace("{bbox}", BuildBbox(cellLat, cellLng));

        // A foreground caller respects the Worker's 429 backoff and waits for the gate only so
        // long, so a browser request is never held for minutes. The background pass waits its turn.
        using var entry = await _gate.TryEnterAsync(
            foreground ? ForegroundGateTimeout : null, failWhenBackingOff: foreground, ct);
        if (!entry.Entered)
        {
            logger.LogDebug("Overpass refused ({Refusal}) for {PoiType} ({CellLat},{CellLng}), serving from cache",
                entry.Refusal, poiType, cellLat, cellLng);
            return null;
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        using var content = new FormUrlEncodedContent([new KeyValuePair<string, string>("data", query)]);
        // A foreground 429 backs off briefly, so later pans don't retry the same rate-limited
        // tile and keep getting 429 forever ("area stays blank"); a background one for longer,
        // and the foreground path skips Overpass for as long. Either way as long as Overpass
        // asks, when it says.
        using var answer = await _gate.SendAsync(
            token => client.PostAsync(options.BaseUrl, content, token),
            foreground ? ForegroundMinInterval : BackgroundMinInterval,
            honourBackoff: !foreground,
            foreground ? ForegroundRetryAfter429 : BackgroundRetryAfter429,
            ct);
        var response = answer.Response;

        if (answer.Backoff is { } backoff)
        {
            if (foreground)
            {
                logger.LogDebug("Overpass {Status} for {PoiType} ({CellLat},{CellLng}) on foreground path, backing off {Seconds}s",
                    (int)response.StatusCode, poiType, cellLat, cellLng, (int)backoff.TotalSeconds);
                return null;
            }

            throw new HttpRequestException(
                $"Overpass rate-limited ({(int)response.StatusCode}) for {poiType} ({cellLat},{cellLng})");
        }

        response.EnsureSuccessStatusCode();

        var result = await UpstreamJson.ReadAsync<OverpassResponse>(response, MaxResponseBytes, ct);
        return result?.Elements
            .Select(e => MapElement(e, poiType))
            .ToList() ?? [];
    }

    /// <summary>
    /// Whether the sea coast runs through a boundary, for My world: a ring of [latitude, longitude].
    /// Null when we could not ask, as for <see cref="FetchAsync"/>, so the caller asks again later.
    /// </summary>
    public async Task<bool?> HasCoastlineAsync(IReadOnlyList<double[]> ring, CancellationToken ct = default)
    {
        // Overpass reads the boundary out of the query, so it goes in with fewer points than a stamp shows.
        var step = Math.Max(1, (int)Math.Ceiling(ring.Count / (double)MaxCoastPolygonPoints));
        var polygon = string.Join(' ', ring.Where((_, i) => i % step == 0)
            .Select(p => FormattableString.Invariant($"{p[0]:F3} {p[1]:F3}")));
        var query = $"[out:json][timeout:20];way[\"natural\"=\"coastline\"](poly:\"{polygon}\");out ids 1;";

        using var entry = await _gate.TryEnterAsync(ForegroundGateTimeout, failWhenBackingOff: true, ct);
        if (!entry.Entered) return null;
        try
        {
            using var content = new FormUrlEncodedContent([new KeyValuePair<string, string>("data", query)]);
            using var answer = await _gate.SendAsync(
                token => httpClientFactory.CreateClient(HttpClientName).PostAsync(options.BaseUrl, content, token),
                ForegroundMinInterval, honourBackoff: false, ForegroundRetryAfter429, ct);
            if (answer.Backoff is not null) return null;
            answer.Response.EnsureSuccessStatusCode();
            return await UpstreamJson.ReadAsync<OverpassResponse>(answer.Response, MaxResponseBytes, ct) is { } result
                // Out of time or memory, Overpass answers 200 with nothing in it and says so in a remark.
                && result.Remark?.Contains("error", StringComparison.OrdinalIgnoreCase) != true
                ? result.Elements.Length > 0
                : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Overpass coastline lookup failed");
            return null;
        }
    }

    // Tile (cellLat, cellLng) covers [cellLat/2, (cellLat+1)/2) degrees, see TileHelper.CellOf.
    private static string BuildBbox(int cellLat, int cellLng) =>
        FormattableString.Invariant($"({cellLat / 2.0},{cellLng / 2.0},{(cellLat + 1) / 2.0},{(cellLng + 1) / 2.0})");

    // One OSM element can belong to more than one layer: a fuel station with an air pump is in two,
    // and so is a motorway services area mapped as one way tagged amenity=fuel and
    // highway=services. The cache keeps one row per layer and id, so a bare id is enough. The
    // layers added after the first three were built when the row was per id alone and still put
    // the layer in front, which keeps the ids their cached rows already have.
    private static readonly HashSet<string> BareIdTypes =
        [PoiTypePolicy.Fuel, PoiTypePolicy.ServiceArea, PoiTypePolicy.SpeedCamera];

    internal static string ExternalIdOf(string poiType, string elementType, long id) =>
        BareIdTypes.Contains(poiType) ? $"{elementType}/{id}" : $"{poiType}:{elementType}/{id}";

    private static PoiItem MapElement(OverpassElement e, string poiType)
    {
        var lat = e.Type == "node" ? e.Lat : e.Center?.Lat ?? 0;
        var lng = e.Type == "node" ? e.Lon : e.Center?.Lon ?? 0;
        var meta = e.Tags is { Count: > 0 } ? JsonSerializer.Serialize(e.Tags) : null;
        var (cellLat, cellLng) = TileHelper.CellOf(lat, lng);
        return new PoiItem
        {
            Source = PoiCacheDefaults.OverpassSource,
            PoiType = poiType,
            ExternalId = ExternalIdOf(poiType, e.Type, e.Id),
            Latitude = lat,
            Longitude = lng,
            Name = e.Tags?.GetValueOrDefault("name"),
            Brand = ExtractBrand(e.Tags),
            MetaJson = meta,
            // Tile coords derived from the element's own position, not the queried tile.
            // This prevents duplicate-key violations when the same border element appears
            // in two adjacent tile queries.
            CellLat = cellLat,
            CellLng = cellLng,
        };
    }

    // OSM tags the chain as "brand" for branded stations and "operator" for the rest; the map's
    // brand filter treats them the same way.
    private static string? ExtractBrand(Dictionary<string, string>? tags)
    {
        var brand = (tags?.GetValueOrDefault("brand") ?? tags?.GetValueOrDefault("operator"))?.Trim();
        if (string.IsNullOrEmpty(brand)) return null;
        return brand.Truncate(PoiItemLimits.BrandMaxLength);
    }

    private sealed class OverpassResponse
    {
        [JsonPropertyName("remark")] public string? Remark { get; init; }
        [JsonPropertyName("elements")] public OverpassElement[] Elements { get; init; } = [];
    }

    private sealed class OverpassElement
    {
        [JsonPropertyName("type")] public string Type { get; init; } = string.Empty;
        [JsonPropertyName("id")] public long Id { get; init; }
        [JsonPropertyName("lat")] public double Lat { get; init; }
        [JsonPropertyName("lon")] public double Lon { get; init; }
        [JsonPropertyName("center")] public OverpassCenter? Center { get; init; }
        [JsonPropertyName("tags")] public Dictionary<string, string>? Tags { get; init; }
    }

    private sealed class OverpassCenter
    {
        [JsonPropertyName("lat")] public double Lat { get; init; }
        [JsonPropertyName("lon")] public double Lon { get; init; }
    }
}
