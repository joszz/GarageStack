using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Data.Demo;

/// <summary>
/// The weather as the demo car sees it, wherever it stands: a clear winter day that freezes before
/// dawn (-3 C at 02:00 UTC, about 0 C at 06:00) and warms to 9 C in the afternoon, with a shower
/// from 15:00 to 17:00 UTC. The same every day, so the demo's mornings ask for a warm-up. Nothing
/// leaves the machine. WEATHER_ENABLED=false switches it off as it would the real one.
/// </summary>
public sealed class DemoWeatherClient(TimeProvider time, WeatherOptions options) : IWeatherClient
{
    public const int ShowerStartsHourUtc = 15;
    public const int ShowerEndsHourUtc = 17;

    public bool Enabled => options.Enabled;

    public Task<WeatherForecast?> GetForecastAsync(double latitude, double longitude, CancellationToken ct = default)
    {
        if (!options.Enabled) return Task.FromResult<WeatherForecast?>(null);

        var now = time.GetUtcNow().UtcDateTime;
        var firstHour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc);
        var hours = Enumerable.Range(0, 7 * 24).Select(i => Hour(firstHour.AddHours(i))).ToList();
        return Task.FromResult<WeatherForecast?>(new WeatherForecast(hours));
    }

    /// <summary>The demo's weather in the hour starting at <paramref name="startsAt"/> (UTC).</summary>
    public static WeatherHour Hour(DateTime startsAt)
    {
        var temperature = 3 + 6 * Math.Cos(2 * Math.PI * (startsAt.Hour - 14) / 24);
        var showers = startsAt.Hour is >= ShowerStartsHourUtc and < ShowerEndsHourUtc;
        return new WeatherHour(startsAt, Math.Round(temperature, 1), showers ? 1.4 : 0, showers ? 80 : 10);
    }
}
