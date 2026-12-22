using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Learns when the car usually leaves a place on each weekday, from the first departure of each
/// day over the last weeks. A weekday counts as a routine only when the car left on at least half
/// of those days and the times lie close together; the usual time is then an early one of them
/// (the first quartile), so a car warmed for it is warm on most of the days it leaves.
/// </summary>
public static class DeparturePattern
{
    /// <summary>How many weeks back departures are looked at.</summary>
    public const int Weeks = 8;

    /// <summary>The history a pattern is learned from.</summary>
    public static readonly TimeSpan History = TimeSpan.FromDays(7 * Weeks);

    /// <summary>Fewer departures on a weekday than this is no routine yet.</summary>
    public const int MinDepartures = 3;

    /// <summary>The middle half of the departures has to fall within this many minutes.</summary>
    public const int MaxSpreadMinutes = 45;

    /// <summary>
    /// The usual departures from the departures given (UTC), on the clock of <paramref name="zone"/>.
    /// Only whole days before today count: today's first departure may still be to come. The days a
    /// weekday is counted over start at the first departure seen, so a new install learns its
    /// routine within a few weeks rather than eight.
    /// </summary>
    public static UsualDepartures Learn(IEnumerable<DateTime> departuresUtc, TimeZoneInfo zone, DateTime nowUtc)
    {
        var today = ZoneTime.DateOf(nowUtc, zone);
        var from = today.AddDays(-7 * Weeks);
        var firstOfDay = departuresUtc
            .Select(utc => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone))
            .Where(local => DateOnly.FromDateTime(local) >= from && DateOnly.FromDateTime(local) < today)
            .GroupBy(local => DateOnly.FromDateTime(local))
            .Select(day => day.Min())
            .ToList();
        if (firstOfDay.Count == 0) return UsualDepartures.None;

        var counted = DateOnly.FromDateTime(firstOfDay.Min());
        var times = new Dictionary<DayOfWeek, TimeOnly>();
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            var minutes = firstOfDay
                .Where(local => local.DayOfWeek == day)
                .Select(local => local.TimeOfDay.TotalMinutes)
                .Order()
                .ToList();
            if (minutes.Count < MinDepartures || minutes.Count * 2 < DaysOn(day, counted, today)) continue;

            var early = Quantile(minutes, 0.25);
            if (Quantile(minutes, 0.75) - early > MaxSpreadMinutes) continue;
            times[day] = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(Math.Floor(early)));
        }
        return new UsualDepartures(times);
    }

    // How many times day falls from first up to, not including, end.
    private static int DaysOn(DayOfWeek day, DateOnly first, DateOnly end)
    {
        var count = 0;
        for (var date = first; date < end; date = date.AddDays(1))
            if (date.DayOfWeek == day) count++;
        return count;
    }

    // Linear between the two nearest values, as a spreadsheet's QUARTILE does. Also what a day's
    // usual charge use is taken as (ChargeForTomorrow).
    internal static double Quantile(IReadOnlyList<double> sorted, double q)
    {
        var position = q * (sorted.Count - 1);
        var below = (int)Math.Floor(position);
        var above = Math.Min(below + 1, sorted.Count - 1);
        return sorted[below] + (sorted[above] - sorted[below]) * (position - below);
    }
}
