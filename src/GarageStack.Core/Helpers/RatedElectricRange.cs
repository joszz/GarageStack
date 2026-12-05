namespace GarageStack.Core.Helpers;

/// <summary>
/// Some plug-in hybrids report their rated electric range instead of a live one. A 2025 HS Super
/// Hybrid (#570) sent 120 km all week, from drivetrain/hybrid_electrical_range, while its battery
/// went from 100 to 18 % and the car's own display said 16 km; it never sends drivetrain/range.
/// Such a range is told by not following the battery: over <see cref="Lookback"/> the state of
/// charge moved by <see cref="MinSocSpan"/> points or more while the range moved by
/// <see cref="MaxRangeSpanKm"/> at most. Then the range shown is worked out from it instead: the
/// rated range times the state of charge (<see cref="Estimate"/>), marked as an estimate.
/// </summary>
public static class RatedElectricRange
{
    /// <summary>How far back the readings are compared.</summary>
    public static readonly TimeSpan Lookback = TimeSpan.FromDays(7);

    /// <summary>
    /// How long the answer is reused before the readings are compared again: it only changes when
    /// the car starts or stops sending a live range, which is rare.
    /// </summary>
    public static readonly TimeSpan CacheFor = TimeSpan.FromHours(1);

    /// <summary>How far the state of charge has to move, in points, before anything is concluded.</summary>
    public const double MinSocSpan = 30;

    /// <summary>The most a range that counts as standing still may move, in km: a rounding either way.</summary>
    public const double MaxRangeSpanKm = 2;

    /// <summary>The lowest and highest range and state of charge among the readings that hold both.</summary>
    public sealed record Spread(double MinRangeKm, double MaxRangeKm, double MinSocPercent, double MaxSocPercent);

    /// <summary>Whether the range the readings show is a fixed rated one. Null (no readings) is not.</summary>
    public static bool IsRated(Spread? spread) =>
        spread is { MaxRangeKm: > 0 } &&
        spread.MaxSocPercent - spread.MinSocPercent >= MinSocSpan &&
        spread.MaxRangeKm - spread.MinRangeKm <= MaxRangeSpanKm;

    /// <summary>The range left at the state of charge, from the range on a full battery, in whole km.</summary>
    public static double Estimate(double ratedRangeKm, double socPercent) =>
        Math.Round(ratedRangeKm * Math.Clamp(socPercent, 0, 100) / 100);
}
