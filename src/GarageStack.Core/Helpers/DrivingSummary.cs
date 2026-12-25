using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>What the car did over a week or a month, for its summary notification.</summary>
/// <param name="Trips">The trips saved in the period, hidden ones left out.</param>
/// <param name="DistanceKm">The car's own day counter over the period, or the trips' when it has none.</param>
/// <param name="FuelLitres">What a plain hybrid burned; null for any other drivetrain.</param>
/// <param name="EnergyKwh">What a BEV took from its battery; null for any other drivetrain.</param>
/// <param name="PerHundredKm">Fuel or energy per 100 km over the days that counted both; null under 5 km.</param>
/// <param name="Partial">
/// Whether a day with driving had no figure of what it used (a charge hid it, see
/// <see cref="BatteryUse"/>), so the total falls short of the distance beside it.
/// </param>
public sealed record DrivingSummaryFigures(
    int Trips, double DistanceKm, double? FuelLitres, double? EnergyKwh, double? PerHundredKm, bool Partial = false)
{
    public bool HasDriving => Trips > 0 || DistanceKm > 0;
}

/// <summary>
/// Adds a period up the way the statistics page does (frontend utils/energy.ts and
/// utils/statistics.ts): the counted distance before the trips' GPS distance, a hybrid's day
/// counter as hundredths of a litre, a BEV's as kWh unless the day counter ran past the
/// since-last-charge one (issue #551). A plug-in hybrid's kWh come on a nominal pack the Worker
/// cannot scale, so its summary leaves the energy out rather than guess.
/// </summary>
public static class DrivingSummary
{
    private const double HundredthsPerLitre = 100;

    // As MIN_EFFICIENCY_DISTANCE_KM: below this an efficiency is mostly rounding.
    public const double MinEfficiencyKm = 5;

    /// <summary>Whether a drivetrain's counter counts fuel (litres) rather than energy (kWh).</summary>
    public static bool CountsFuel(string vehicleType) => vehicleType == "hev";

    /// <summary>
    /// What the car's kWh figures are multiplied by to fit its real pack, as the pages do
    /// (counterScale in utils/energy.ts): they come on the capacity the car reports, so a
    /// configured one rescales them. Null when one is configured but the car has not said which it
    /// counts on, and with none configured on any car but a BEV, whose pack alone MG gets right.
    /// </summary>
    public static double? EnergyScale(string vehicleType, double? configuredKwh, double? reportedKwh) =>
        configuredKwh is { } configured
            ? reportedKwh is > 0 ? configured / reportedKwh : null
            : vehicleType == "bev" ? 1 : null;

    /// <summary>
    /// What a day used, in litres for a plain hybrid and kWh for a BEV; null for a plug-in hybrid,
    /// whose kWh come on a nominal pack, and for a day the counter said nothing.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="vehicleType">The drivetrain.</param>
    /// <param name="energyScale">From <see cref="EnergyScale"/>.</param>
    public static double? DayUsed(DailyStat day, string vehicleType, double? energyScale = 1) => vehicleType switch
    {
        "hev" => day.CounterTotal / HundredthsPerLitre,
        "bev" => (day.CounterUnbacked ? day.SinceChargeTotal : day.CounterTotal) * energyScale,
        _ => null,
    };

    /// <summary>
    /// The fuel a plain hybrid burned on a trip, in litres, off its counter rise (Trip.CounterUsed);
    /// null on any other drivetrain. As the trip log (frontend utils/tripLog.ts tripFuel): a plug-in
    /// car's counter holds kWh on a scale only its configured battery capacity corrects.
    /// </summary>
    public static double? TripFuelLitres(double? counterUsed, string vehicleType) =>
        CountsFuel(vehicleType) ? counterUsed / HundredthsPerLitre : null;

    public static DrivingSummaryFigures Build(
        IReadOnlyList<TripSummaryDto> trips, IReadOnlyList<DailyStat> days, string vehicleType, double? energyScale = 1)
    {
        var counted = days.Where(d => d.DistanceKm is not null).Sum(d => d.DistanceKm!.Value);
        var distance = counted > 0 ? counted : trips.Sum(t => t.DistanceKm);

        if (vehicleType is not ("hev" or "bev") || (vehicleType == "bev" && energyScale is null))
            return new(trips.Count, distance, null, null, null);
        double? Used(DailyStat d) => DayUsed(d, vehicleType, energyScale);

        var total = days.Sum(d => Used(d) ?? 0);
        var paired = days.Where(d => Used(d) is not null && d.DistanceKm is not null).ToList();
        var pairedKm = paired.Sum(d => d.DistanceKm!.Value);
        var partial = days.Any(d => d.DistanceKm > 0 && Used(d) is null);
        double? perHundred = pairedKm >= MinEfficiencyKm ? paired.Sum(d => Used(d)!.Value) / pairedKm * 100 : null;

        return CountsFuel(vehicleType)
            ? new(trips.Count, distance, total, null, perHundred, partial)
            : new(trips.Count, distance, null, total, perHundred, partial);
    }
}
