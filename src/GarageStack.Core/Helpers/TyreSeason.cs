using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// When to swap between summer and winter tyres, by the rule of thumb tyre makers give: summer
/// tyres harden below about 7 °C, winter tyres wear fast above it. The reminder goes by the coming
/// week's forecast rather than a calendar: every day of it averaging below 7 °C asks for winter
/// tyres, every day above it for summer tyres again. The calendar has one say: summer tyres wait
/// for spring, since a mild week before Christmas is not the end of winter. Which set is on the car
/// decides which reminder is news: a car with winter tyres is not told to fit them.
/// </summary>
public static class TyreSeason
{
    /// <summary>The day's mean temperature the two kinds of tyre part at.</summary>
    public const double SwitchC = 7;

    /// <summary>Fewer whole days of forecast than this is too short a look ahead to call a season.</summary>
    public const int MinDays = 5;

    /// <summary>A day counts when the forecast has a temperature for this many of its hours.</summary>
    private const int MinHoursPerDay = 20;

    /// <summary>
    /// A reminder for a season is not repeated within this long: one ignored in October is not
    /// sent again every week, and the next comes in spring.
    /// </summary>
    public static readonly TimeSpan NotAgainWithin = TimeSpan.FromDays(60);

    /// <summary>
    /// The mean temperature of each whole day of <paramref name="forecast"/> after today, on the
    /// clock of <paramref name="zone"/>, in order. Today is left out: half of it has gone.
    /// </summary>
    public static IReadOnlyList<double> DailyMeansC(WeatherForecast forecast, TimeZoneInfo zone, DateTime nowUtc)
    {
        var today = ZoneTime.DateOf(nowUtc, zone);
        return
        [
            .. forecast.Hours
                .Where(h => h.TemperatureC is not null)
                .GroupBy(h => ZoneTime.DateOf(DateTime.SpecifyKind(h.StartsAt, DateTimeKind.Utc), zone))
                .Where(day => day.Key > today && day.Count() >= MinHoursPerDay)
                .OrderBy(day => day.Key)
                .Select(day => day.Average(h => h.TemperatureC!.Value)),
        ];
    }

    /// <summary>
    /// The set worth fitting on <paramref name="today"/>, from the coming days' means, or null when the
    /// set on the car (<paramref name="fitted"/>, null when unknown) suits them, the days do not agree,
    /// or the car keeps all-season tyres. With the set unknown only winter tyres are suggested: the cold
    /// is what makes the wrong tyres unsafe. For the same reason only summer tyres wait for their half
    /// of the year where the car is, at <paramref name="latitude"/>.
    /// </summary>
    public static TyreSet? Suggest(IReadOnlyList<double> dailyMeansC, TyreSet? fitted, DateOnly today, double latitude)
    {
        if (dailyMeansC.Count < MinDays || fitted == TyreSet.AllSeason) return null;
        if (dailyMeansC.All(c => c < SwitchC) && fitted != TyreSet.Winter) return TyreSet.Winter;
        if (dailyMeansC.All(c => c >= SwitchC) && fitted == TyreSet.Winter && InSpringOrSummer(today, latitude)) return TyreSet.Summer;
        return null;
    }

    // March to August, and the other half of the year south of the equator.
    private static bool InSpringOrSummer(DateOnly day, double latitude) => (day.Month is >= 3 and <= 8) == (latitude >= 0);
}
