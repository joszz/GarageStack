using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

/// <summary>A forecast that says the same every hour, and remembers which spots were asked.</summary>
internal sealed class FakeWeatherClient : IWeatherClient
{
    public bool Enabled { get; set; } = true;

    /// <summary>The temperature every hour; null gives no forecast at all.</summary>
    public double? TemperatureC { get; set; }

    public double PrecipitationMm { get; set; }

    public int PrecipitationProbability { get; set; }

    /// <summary>Hours that differ from the rest, by their start (UTC).</summary>
    public Dictionary<DateTime, WeatherHour> Hours { get; } = [];

    /// <summary>The first hour the forecast covers; the start of the current day when not set.</summary>
    public DateTime? From { get; set; }

    public List<(double Latitude, double Longitude)> Asked { get; } = [];

    public Task<WeatherForecast?> GetForecastAsync(double latitude, double longitude, CancellationToken ct = default)
    {
        if (!Enabled) return Task.FromResult<WeatherForecast?>(null);
        Asked.Add((latitude, longitude));
        if (TemperatureC is null && Hours.Count == 0) return Task.FromResult<WeatherForecast?>(null);

        var first = From ?? ClimateScheduleTestWorker.Now.UtcDateTime.Date;
        var hours = Enumerable.Range(0, 72)
            .Select(i => first.AddHours(i))
            .Select(start => Hours.GetValueOrDefault(start) ??
                             new WeatherHour(start, TemperatureC, PrecipitationMm, PrecipitationProbability))
            .ToList();
        return Task.FromResult<WeatherForecast?>(new WeatherForecast(hours));
    }
}
