using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>The weather forecast for a spot (WEATHER_ENABLED).</summary>
public interface IWeatherClient
{
    /// <summary>Whether forecasts are fetched at all on this deployment.</summary>
    bool Enabled { get; }

    /// <summary>
    /// The hourly forecast for the next two days around a spot, or null when the forecast is off or
    /// could not be had. Never throws for an upstream failure: a forecast only ever refines a decision.
    /// </summary>
    Task<WeatherForecast?> GetForecastAsync(double latitude, double longitude, CancellationToken ct = default);
}
