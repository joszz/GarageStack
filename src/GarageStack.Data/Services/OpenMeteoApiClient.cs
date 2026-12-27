using System.Globalization;
using System.Net;
using System.Text.Json;
using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace GarageStack.Data.Services;

/// <summary>
/// The hourly forecast from Open-Meteo (open-meteo.com, or a self-hosted instance at WEATHER_URL).
/// Only the spot is sent, rounded to two decimals (about a kilometre), and each rounded spot is
/// asked at most once an hour. Switched off, it asks nothing at all.
/// </summary>
public sealed class OpenMeteoApiClient(
    IHttpClientFactory httpClientFactory,
    WeatherOptions options,
    IMemoryCache cache,
    ILogger<OpenMeteoApiClient> logger) : IWeatherClient
{
    public const string HttpClientName = "open-meteo";

    /// <summary>How long a forecast is used before the spot is asked again.</summary>
    internal static readonly TimeSpan KeptFor = TimeSpan.FromHours(1);

    /// <summary>How long a failed request keeps the spot from being asked again.</summary>
    internal static readonly TimeSpan FailureKeptFor = TimeSpan.FromMinutes(10);

    private const string HourlySeries = "temperature_2m,precipitation,precipitation_probability";

    /// <summary>
    /// A week ahead: the rain and frost warnings look a day ahead at most, the tyre season reminder
    /// at the whole coming week.
    /// </summary>
    internal const int ForecastDays = 7;

    // A week of three hourly series and their times: about 17 KB.
    private const long MaxResponseBytes = 256 * 1024;

    public bool Enabled => options.Enabled;

    public async Task<WeatherForecast?> GetForecastAsync(double latitude, double longitude, CancellationToken ct = default)
    {
        if (!options.Enabled) return null;

        var lat = Math.Round(latitude, 2);
        var lon = Math.Round(longitude, 2);
        var key = $"weather:{lat.ToString(CultureInfo.InvariantCulture)},{lon.ToString(CultureInfo.InvariantCulture)}";
        if (cache.TryGetValue(key, out WeatherForecast? cached)) return cached;

        var forecast = await FetchAsync(lat, lon, ct);
        cache.Set(key, forecast, forecast is null ? FailureKeptFor : KeptFor);
        return forecast;
    }

    private async Task<WeatherForecast?> FetchAsync(double lat, double lon, CancellationToken ct)
    {
        var url = string.Create(CultureInfo.InvariantCulture,
            $"{options.BaseUrl}/v1/forecast?latitude={lat}&longitude={lon}&hourly={HourlySeries}&forecast_days={ForecastDays}&timeformat=unixtime&timezone=GMT");
        try
        {
            using var response = await httpClientFactory.CreateClient(HttpClientName).GetAsync(url, ct);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                logger.LogWarning("Weather forecast: Open-Meteo answered {Status}", (int)response.StatusCode);
                return null;
            }

            using var document = await UpstreamJson.ReadDocumentAsync(response, MaxResponseBytes, ct);
            return Parse(document.RootElement);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
                                       or UpstreamResponseTooLargeException && !ct.IsCancellationRequested)
        {
            logger.LogWarning("Weather forecast could not be fetched: {Message}", ex.Message);
            return null;
        }
    }

    /// <summary>Reads Open-Meteo's hourly arrays (unix times) into hours; null when the shape is not as expected.</summary>
    internal static WeatherForecast? Parse(JsonElement root)
    {
        if (!root.TryGetProperty("hourly", out var hourly) || !hourly.TryGetProperty("time", out var times) ||
            times.ValueKind != JsonValueKind.Array)
            return null;

        var temperature = Series(hourly, "temperature_2m");
        var precipitation = Series(hourly, "precipitation");
        var probability = Series(hourly, "precipitation_probability");

        var hours = new List<WeatherHour>();
        var index = 0;
        foreach (var time in times.EnumerateArray())
        {
            if (time.TryGetInt64(out var seconds))
            {
                hours.Add(new WeatherHour(
                    DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime,
                    At(temperature, index),
                    At(precipitation, index),
                    At(probability, index) is { } chance ? (int)Math.Round(chance) : null));
            }
            index++;
        }
        return new WeatherForecast(hours.OrderBy(h => h.StartsAt).ToList());
    }

    private static JsonElement[] Series(JsonElement hourly, string name) =>
        hourly.TryGetProperty(name, out var series) && series.ValueKind == JsonValueKind.Array
            ? [.. series.EnumerateArray()]
            : [];

    private static double? At(JsonElement[] series, int index) =>
        index < series.Length && series[index].ValueKind == JsonValueKind.Number ? series[index].GetDouble() : null;
}
