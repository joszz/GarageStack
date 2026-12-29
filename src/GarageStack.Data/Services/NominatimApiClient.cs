using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using Microsoft.Extensions.Logging;

namespace GarageStack.Data.Services;

/// <summary>
/// Reverse geocoding against Nominatim (OpenStreetMap's own geocoder, or a self-hosted instance
/// via <see cref="GeocodingOptions.BaseUrl"/>). The public instance allows at most one request
/// per second and expects answers to be cached, which is why every caller goes through
/// <see cref="GarageStack.Core.Interfaces.IGeocodeRepository"/> first and only reaches this
/// client for a coordinate nothing has asked about yet.
/// </summary>
public sealed class NominatimApiClient(
    IHttpClientFactory httpClientFactory,
    GeocodingOptions options,
    ILogger<NominatimApiClient> logger)
{
    public const string HttpClientName = "nominatim";

    // Singleton-level gate: one request in flight at a time, at most one per MinInterval.
    private readonly UpstreamRateGate _gate = new();

    // The public instance's ceiling is one request per second; the margin keeps a clock that
    // rounds the wrong way from turning into a 429.
    private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(1100);

    // A caller is a browser waiting on a map or a trip list, so it never queues behind more than
    // a couple of other lookups: past that the request returns what it has and the client asks
    // again for the rest.
    private static readonly TimeSpan GateTimeout = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan RetryAfter429 = TimeSpan.FromSeconds(60);

    // One place's address: a few KB.
    private const long MaxResponseBytes = 1024 * 1024;

    /// <summary>Whether this deployment lets coordinates go to a geocoder at all (<see cref="GeocodingOptions.Enabled"/>).</summary>
    public bool IsEnabled => options.Enabled;

    private string BaseUrl => options.BaseUrl.TrimEnd('/');

    /// <summary>
    /// Looks up one coordinate. Returns <see cref="PlaceAddress.Empty"/> when upstream answered
    /// but knows no place there (a cacheable answer), and null when we could not ask at all -
    /// the gate was held, a backoff window was open, or the request failed - so the caller
    /// leaves the coordinate unresolved rather than caching a blank.
    /// </summary>
    public async Task<PlaceAddress?> ReverseAsync(
        double lat, double lng, string precision, string language, CancellationToken ct = default)
    {
        if (!IsEnabled) return null;

        var (_, result) = await AskAsync(BuildReverseUrl(lat, lng, precision, language), precision, ct);
        return result is null ? null : MapResponse(result);
    }

    /// <summary>
    /// The town at a coordinate with its boundary, for My world, named in its own language: a town
    /// carries one name on its stamp whoever looks at it. Null when nothing could be asked just now,
    /// as for <see cref="ReverseAsync"/>; empty when this one question failed, which the next need
    /// not; otherwise what <see cref="TownAnswer.Read"/> makes of the answer.
    /// </summary>
    public async Task<IReadOnlyList<TownArea>?> TownAtAsync(double lat, double lng, DateTime now, CancellationToken ct = default)
    {
        if (!IsEnabled) return null;

        var invariant = CultureInfo.InvariantCulture;
        // The boundary simplified to a couple of hundred metres: a stamp shows it an inch wide, and
        // a coastal town's in full runs to megabytes.
        var url = $"{BaseUrl}/reverse?format=jsonv2&lat={lat.ToString("G9", invariant)}&lon={lng.ToString("G9", invariant)}" +
                  $"&zoom={GeocodePrecisionPolicy.ZoomFor(GeocodePrecisionPolicy.City)}&addressdetails=1&polygon_geojson=1&polygon_threshold=0.002";
        var (asked, result) = await AskAsync(url, "town", ct);
        return !asked ? null
            : result is null ? []
            : TownAnswer.Read(result.Error is null ? result.Address : null, result.Name, result.ObjectId, result.GeoJson, lat, lng, now);
    }

    // What upstream answered, null when the request failed. Not asked at all when the gate was held
    // or a backoff window was or became open: another question would meet the same.
    private async Task<(bool Asked, NominatimReverseResponse? Answer)> AskAsync(string url, string what, CancellationToken ct)
    {
        using var entry = await _gate.TryEnterAsync(GateTimeout, failWhenBackingOff: true, ct);
        if (!entry.Entered)
        {
            logger.LogDebug("Nominatim refused ({Refusal}), leaving {Precision} lookup unresolved", entry.Refusal, what);
            return (false, null);
        }

        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var answer = await _gate.SendAsync(
                token => client.GetAsync(url, token), MinInterval, honourBackoff: true, RetryAfter429, ct);
            var response = answer.Response;

            if (answer.Backoff is { } backoff)
            {
                logger.LogDebug("Nominatim {Status}, backing off {Seconds}s",
                    (int)response.StatusCode, (int)backoff.TotalSeconds);
                return (false, null);
            }

            response.EnsureSuccessStatusCode();

            return (true, await UpstreamJson.ReadAsync<NominatimReverseResponse>(response, MaxResponseBytes, ct)
                ?? new NominatimReverseResponse());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Coordinates stay out of the log: a failing geocoder is worth knowing about, the
            // car's position is not worth writing to disk on every retry.
            logger.LogWarning(ex, "Nominatim reverse lookup failed for a {Precision} coordinate", what);
            return (true, null);
        }
    }

    // Every value here is either a number formatted invariantly or, for the language, one of the
    // two codes GeocodeDefaults allows, so nothing needs escaping into the query string.
    private string BuildReverseUrl(double lat, double lng, string precision, string language)
    {
        var invariant = CultureInfo.InvariantCulture;
        var zoom = GeocodePrecisionPolicy.ZoomFor(precision).ToString(invariant);
        return $"{BaseUrl}/reverse?format=jsonv2&lat={lat.ToString("G9", invariant)}" +
               $"&lon={lng.ToString("G9", invariant)}" +
               $"&zoom={zoom}&addressdetails=1&accept-language={language}";
    }

    // OSM tags the settlement under whichever of these fits its size, so the first one present
    // is the name a driver would recognise; the administrative fallbacks keep rural coordinates
    // from coming back nameless.
    private static readonly string[] CityKeys =
    [
        "city", "town", "village", "hamlet", "municipality", "suburb", "city_district", "county",
    ];

    private static PlaceAddress MapResponse(NominatimReverseResponse response)
    {
        // Nominatim answers an unmappable coordinate with {"error": ...} and no address, which is
        // a real answer worth caching, not a failure.
        if (response.Error is not null) return PlaceAddress.Empty;

        var address = response.Address;
        return new PlaceAddress(
            Clean(response.DisplayName, GeocodeCacheLimits.DisplayNameMaxLength),
            Clean(Tag(address, "road"), GeocodeCacheLimits.NameMaxLength),
            Clean(Tag(address, "house_number"), GeocodeCacheLimits.NameMaxLength),
            Clean(CityKeys.Select(k => Tag(address, k)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)),
                GeocodeCacheLimits.NameMaxLength),
            Clean(Tag(address, "postcode"), GeocodeCacheLimits.PostcodeMaxLength),
            Clean(Tag(address, "country_code"), GeocodeCacheLimits.CountryCodeMaxLength));
    }

    private static string? Tag(Dictionary<string, string>? address, string key) =>
        address?.GetValueOrDefault(key);

    private static string? Clean(string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        return trimmed.Truncate(maxLength);
    }

    private sealed class NominatimReverseResponse
    {
        [JsonPropertyName("display_name")] public string? DisplayName { get; init; }
        [JsonPropertyName("name")] public string? Name { get; init; }
        [JsonPropertyName("osm_type")] public string? OsmType { get; init; }
        [JsonPropertyName("osm_id")] public long? OsmId { get; init; }
        [JsonPropertyName("geojson")] public JsonElement? GeoJson { get; init; }
        [JsonPropertyName("address")] public Dictionary<string, string>? Address { get; init; }

        /// <summary>What OpenStreetMap calls the object that answered, such as R57963.</summary>
        [JsonIgnore] public string? ObjectId => OsmId is { } id && OsmType is { Length: > 0 } type ? $"{char.ToUpperInvariant(type[0])}{id}" : null;

        // Typed as an element because the field is a plain string on some instances and an
        // object on others; we only ever check whether it is there at all.
        [JsonPropertyName("error")] public JsonElement? Error { get; init; }
    }
}
