using GarageStack.Core.Models;

namespace GarageStack.Data.Demo;

/// <summary>
/// A demo car's temperatures over its last days, a reading every ten minutes: the weather of
/// <see cref="DemoHistory"/>, and a cabin that the driver warms up on each of its trips, the sun warms
/// a little by day, and that cools down again once parked.
/// </summary>
internal static class DemoTemperatures
{
    /// <summary>The outside temperature the live reading starts with, in whatever season.</summary>
    public const double LiveOutside = 14.0;

    private static readonly TimeSpan Step = TimeSpan.FromMinutes(10);

    // How long before the first reading the cabin is followed, so that it does not start out as cold
    // as the weather, and how long before now the weather starts to turn to the live reading's.
    private static readonly TimeSpan LeadIn = TimeSpan.FromHours(6);
    private static readonly TimeSpan TurnsOver = TimeSpan.FromHours(24);

    private const double ClimateSetTo = 21;

    // The share of the difference the cabin makes up in one step, on the road and parked.
    private const double WarmsUp = 0.5;
    private const double CoolsDown = 0.15;

    private const double SunAtNoon = 4;

    /// <summary>The readings of a period, oldest first; the last one before now is <paramref name="live"/>.</summary>
    public static IEnumerable<TemperatureReading> Between(DemoCar car, TemperatureReading live, DateTime from, DateTime to)
    {
        var now = DateTime.UtcNow;
        var liveFrom = now - Step;
        var cabin = Outside(from - LeadIn, now);
        for (var at = from - LeadIn; at < to && at < liveFrom; at += Step)
        {
            var outside = Outside(at, now);
            var driving = car.Trips.All.Any(t => t.StartedAt <= at && at <= t.EndedAt);
            cabin += driving
                ? (ClimateSetTo - cabin) * WarmsUp
                : (outside + Sun(at) - cabin) * CoolsDown;
            if (at >= from) yield return new TemperatureReading(at, Math.Round(cabin, 1), Math.Round(outside, 1), driving);
        }

        if (to > liveFrom) yield return live with { RecordedAt = to < now ? to.AddTicks(-1) : now.AddTicks(-1) };
    }

    private static double Outside(DateTime at, DateTime now)
    {
        var turned = Math.Max(0, 1 - (now - at) / TurnsOver);
        return Weather(at) + (LiveOutside - Weather(now)) * turned;
    }

    private static double Weather(DateTime at) => DemoHistory.Outside(at.DayOfYear, at.TimeOfDay.TotalHours);

    // How much warmer than the weather a parked car gets, from about eight to four.
    private static double Sun(DateTime at) =>
        SunAtNoon * Math.Max(0, Math.Cos(2 * Math.PI * (at.TimeOfDay.TotalHours - 12) / 16));
}
