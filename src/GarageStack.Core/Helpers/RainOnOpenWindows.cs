using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// When rain is worth a warning for a car parked with a window open: enough of it, likely enough,
/// within the hour. The forecast is hourly, so "within the hour" is the hour now and the next.
/// </summary>
public static class RainOnOpenWindows
{
    /// <summary>Less than this in an hour is a drizzle a window open a crack takes no harm from.</summary>
    public const double MinimumMm = 0.3;

    /// <summary>The chance of precipitation, 0 to 100, from which it counts.</summary>
    public const int MinimumProbability = 50;

    /// <summary>How far ahead rain is looked for.</summary>
    public static readonly TimeSpan Ahead = TimeSpan.FromHours(1);

    /// <summary>The first wet hour from <paramref name="now"/> to an hour later, or null when it stays dry.</summary>
    public static WeatherHour? FirstWetHour(WeatherForecast forecast, DateTime now) =>
        forecast.Between(now, now + Ahead).FirstOrDefault(IsWet);

    /// <summary>Enough precipitation, and likely enough. A forecast without a probability goes by the amount alone.</summary>
    public static bool IsWet(WeatherHour hour) =>
        hour.PrecipitationMm >= MinimumMm && (hour.PrecipitationProbability ?? 100) >= MinimumProbability;
}
