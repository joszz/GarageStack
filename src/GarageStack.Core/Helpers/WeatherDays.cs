using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>One local day of a forecast.</summary>
/// <param name="Date">The day, on the clock of the zone asked for.</param>
/// <param name="MinTemperatureC">The coldest hour of the day.</param>
/// <param name="MaxTemperatureC">The warmest hour of the day.</param>
/// <param name="PrecipitationMm">Rain, showers and snow over the day, in millimetres.</param>
/// <param name="PrecipitationProbability">The highest chance of precipitation in any hour, 0 to 100.</param>
public sealed record WeatherDay(
    DateOnly Date, double MinTemperatureC, double MaxTemperatureC, double PrecipitationMm, int? PrecipitationProbability);

/// <summary>An hourly forecast added up per local day, for the planner's week.</summary>
public static class WeatherDays
{
    /// <summary>The days shown: today and the six after it.</summary>
    public const int Count = 7;

    // The forecast ends somewhere in its last local day. With fewer hours than this, the coldest or
    // the warmest of them may well be missing.
    private const int FewestHours = 18;

    /// <summary>
    /// Today and the six days after it, as far as the forecast covers them. Today takes whatever
    /// hours there are; a later day it covers only in part is left out.
    /// </summary>
    public static IReadOnlyList<WeatherDay> From(WeatherForecast forecast, TimeZoneInfo zone, DateTime nowUtc)
    {
        var today = ZoneTime.DateOf(nowUtc, zone);
        return
        [
            .. forecast.Hours
                .Where(h => h.TemperatureC is not null)
                .GroupBy(h => ZoneTime.DateOf(h.StartsAt, zone))
                .Where(day => day.Key >= today && day.Key < today.AddDays(Count))
                .Where(day => day.Key == today || day.Count() >= FewestHours)
                .OrderBy(day => day.Key)
                .Select(day => new WeatherDay(
                    day.Key,
                    day.Min(h => h.TemperatureC!.Value),
                    day.Max(h => h.TemperatureC!.Value),
                    Math.Round(day.Sum(h => h.PrecipitationMm ?? 0), 1),
                    day.Max(h => h.PrecipitationProbability))),
        ];
    }
}
