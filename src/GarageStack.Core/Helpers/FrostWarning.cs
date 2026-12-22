using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// When frost is worth a warning the evening before: the car is parked where it usually leaves
/// from, that departure is 10 to 14 hours away (so the warning comes in the evening, whatever the
/// time zone), the forecast goes down to near freezing before it, and no climate schedule runs
/// before it already. The warning offers a front defrost a while before leaving.
/// </summary>
public static class FrostWarning
{
    /// <summary>
    /// From this many degrees down, a windscreen can frost over: a clear night cools the glass a few
    /// degrees below the air.
    /// </summary>
    public const double FreezingC = 2;

    /// <summary>The nearest a departure may be when the warning goes out.</summary>
    public static readonly TimeSpan EarliestAhead = TimeSpan.FromHours(10);

    /// <summary>The furthest a departure may be when the warning goes out.</summary>
    public static readonly TimeSpan LatestAhead = TimeSpan.FromHours(14);

    /// <summary>A climate schedule running this long before the departure, or less, already has the car ready.</summary>
    public static readonly TimeSpan CoveredWithin = TimeSpan.FromHours(2);

    /// <summary>Whether <paramref name="departureUtc"/> is far enough ahead, and near enough, to warn about now.</summary>
    public static bool InWindow(DateTime departureUtc, DateTime nowUtc) =>
        departureUtc - nowUtc >= EarliestAhead && departureUtc - nowUtc <= LatestAhead;

    /// <summary>The coldest the forecast gets from now until the departure, or null when it has no temperature for then.</summary>
    public static double? ColdestC(WeatherForecast forecast, DateTime nowUtc, DateTime departureUtc) =>
        forecast.Between(nowUtc, departureUtc).Min(h => h.TemperatureC);

    /// <summary>Whether <paramref name="coldestC"/> is cold enough for frost.</summary>
    public static bool IsFrosty(double? coldestC) => coldestC <= FreezingC;

    /// <summary>Whether a switched-on schedule already starts climate shortly before the departure.</summary>
    public static bool Covered(IEnumerable<ClimateSchedule> schedules, DateTime departureUtc) =>
        schedules.Any(s => s.Enabled && s.NextRunUtc is { } run && run <= departureUtc && run >= departureUtc - CoveredWithin);

    /// <summary>When the defrost the warning offers starts: the usual lead before the departure.</summary>
    public static DateTime DefrostStartUtc(DateTime departureUtc) =>
        departureUtc.AddMinutes(-ClimateScheduleLimits.DefaultLeadMinutes);
}
