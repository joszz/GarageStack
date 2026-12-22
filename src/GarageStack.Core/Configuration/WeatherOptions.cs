using Microsoft.Extensions.Configuration;

namespace GarageStack.Core.Configuration;

/// <summary>
/// Whether the weather forecast for where the car is parked is fetched, and from where
/// (WEATHER_ENABLED, WEATHER_URL). Off unless the operator turns it on: the parked spot, rounded to
/// about a kilometre, is what leaves the network. Open-Meteo needs no key and can be self-hosted.
/// </summary>
public sealed class WeatherOptions
{
    public const string PublicBaseUrl = "https://api.open-meteo.com";

    public bool Enabled { get; init; }

    public string BaseUrl { get; init; } = PublicBaseUrl;

    /// <summary>Only an explicit "true" turns the forecast on; a blank URL means the public instance.</summary>
    public static WeatherOptions From(IConfiguration configuration) => new()
    {
        Enabled = configuration.SwitchOrDefault("Weather:Enabled", fallback: false),
        BaseUrl = configuration.TextOrDefault("Weather:BaseUrl", PublicBaseUrl).TrimEnd('/'),
    };
}
