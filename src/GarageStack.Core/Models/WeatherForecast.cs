namespace GarageStack.Core.Models;

/// <summary>One hour of a forecast: the hour starting at <see cref="StartsAt"/> (UTC).</summary>
/// <param name="StartsAt">The start of the hour, in UTC.</param>
/// <param name="TemperatureC">The air temperature 2 m above the ground.</param>
/// <param name="PrecipitationMm">Rain, showers and snow in that hour, in millimetres.</param>
/// <param name="PrecipitationProbability">The chance of precipitation, 0 to 100.</param>
public sealed record WeatherHour(DateTime StartsAt, double? TemperatureC, double? PrecipitationMm, int? PrecipitationProbability);

/// <summary>An hourly forecast for one spot, oldest hour first.</summary>
public sealed record WeatherForecast(IReadOnlyList<WeatherHour> Hours)
{
    /// <summary>The hour <paramref name="moment"/> (UTC) falls in, or null when the forecast does not cover it.</summary>
    public WeatherHour? HourAt(DateTime moment) =>
        Hours.LastOrDefault(h => h.StartsAt <= moment && moment < h.StartsAt.AddHours(1));

    /// <summary>The hours that overlap <paramref name="from"/> up to <paramref name="until"/> (UTC).</summary>
    public IEnumerable<WeatherHour> Between(DateTime from, DateTime until) =>
        Hours.Where(h => h.StartsAt.AddHours(1) > from && h.StartsAt < until);
}
