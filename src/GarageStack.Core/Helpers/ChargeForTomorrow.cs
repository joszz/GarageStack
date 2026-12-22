using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Whether a car left at a place it usually leaves from has charge enough for the drives it
/// usually makes that day. What a day's drives use is learned per weekday from the last weeks of
/// trips, as the departure itself is (<see cref="DeparturePattern"/>); the warning goes out the
/// evening before (<see cref="DepartureEve"/>) when the battery is below that plus a reserve and
/// the charger is not connected.
/// </summary>
public static class ChargeForTomorrow
{
    /// <summary>Fewer days of driving on a weekday than this is too little to know its use by.</summary>
    public const int MinDays = 3;

    /// <summary>
    /// Percentage points kept on top of the usual use: a cold morning or a detour uses more, and a
    /// car that arrives with nothing left has not had charge enough.
    /// </summary>
    public const double ReservePercent = 10;

    // Of the days the car drove, the use that three in four stay under: enough on most days, without
    // a single long day out setting it.
    private const double DayQuantile = 0.75;

    /// <summary>What <paramref name="trip"/> used, or null when it is hidden or its charge was not read at both ends.</summary>
    public static TripChargeUse? UseOf(TripLogEntry trip) =>
        trip is { IsHidden: false, BatteryStartSocPercent: { } start, BatteryEndSocPercent: { } end }
            ? new TripChargeUse(trip.StartedAt, Math.Max(0, start - end))
            : null;

    /// <summary>
    /// The percentage points the drives of a <paramref name="day"/> usually use, on the clock of
    /// <paramref name="zone"/>, over the weeks <see cref="DeparturePattern"/> learns from; null with
    /// fewer than <see cref="MinDays"/> such days of driving. Days the car stood still do not count:
    /// the departure it leaves on says it drives that day.
    /// </summary>
    public static double? UsualUsePercent(
        IEnumerable<TripChargeUse> uses, DayOfWeek day, TimeZoneInfo zone, DateTime nowUtc)
    {
        var today = ZoneTime.DateOf(nowUtc, zone);
        var from = today.AddDays(-7 * DeparturePattern.Weeks);
        var perDay = uses
            .Select(use => (Date: ZoneTime.DateOf(DateTime.SpecifyKind(use.StartedAtUtc, DateTimeKind.Utc), zone), use.UsedPercent))
            .Where(use => use.Date >= from && use.Date < today && use.Date.DayOfWeek == day)
            .GroupBy(use => use.Date)
            .Select(date => date.Sum(use => use.UsedPercent))
            .Order()
            .ToList();
        return perDay.Count < MinDays ? null : DeparturePattern.Quantile(perDay, DayQuantile);
    }

    /// <summary>
    /// Whether <paramref name="latest"/>, the car's newest state, is short of
    /// <paramref name="usualUsePercent"/> and the reserve, with the charger not connected. A charger
    /// the car has not reported on is not taken to be missing.
    /// </summary>
    public static bool IsShort(TelemetrySnapshot latest, double usualUsePercent) =>
        latest.ChargerConnected == false && latest.EvSocPercent < usualUsePercent + ReservePercent;
}
