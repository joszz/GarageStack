namespace GarageStack.Core.Helpers;

/// <summary>
/// What a car took from its battery, read off the state of charge, for a car that sends no energy
/// counter (an MG4 EV Urban sends none). Fed one reading at a time in arrival order, it says what
/// each one adds. On an MG4 that sends both, eleven of the twelve days without a missed drive came
/// within 0.1 kWh of the since-last-charge counter. Like that counter it is net: what regeneration
/// puts back is taken off again.
/// </summary>
public sealed class BatteryUse
{
    /// <summary>
    /// How far the car may have moved between two readings around a charge and still have its use
    /// taken as known. Beyond it the car drove to or from the charger unseen, and the charge hides
    /// what that took.
    /// </summary>
    public const double UnseenKm = 2;

    /// <summary>
    /// How many points the state of charge must climb between two readings the car drove between, to
    /// be a charge nobody saw rather than regeneration on a long way down.
    /// </summary>
    public const double UnseenChargePercent = 5;

    /// <summary>
    /// The most regeneration puts back over a stretch, in points per kilometre: a steady 7 to 8 % down on
    /// the smallest pack (43 kWh). A climb beyond it is a charge as well, when it is large enough to be
    /// one at all (<see cref="DistanceSinceCharge.MinimumSocRisePercent"/>).
    /// </summary>
    public const double MostRegenerationPercentPerKm = 0.5;

    /// <summary>
    /// A stretch between two readings longer than this was driven with nobody listening, and may have
    /// had a charge in it.
    /// </summary>
    public const double LongGapKm = 20;

    /// <summary>
    /// The least a car uses over such a stretch, in points per kilometre: about 50 Wh/km on a 77 kWh
    /// pack, a third of what these cars do. Less than that was charged on the way.
    /// </summary>
    public const double LeastPercentPerKm = 0.07;

    private double? _soc, _odometer, _socOdometer;
    private bool _charging, _socCharging;
    private DateTime? _newestPollAt;

    // The lowest state of charge since the odometer last moved, which a climb is counted from.
    private double _lowest;

    /// <summary>The odometer as last read.</summary>
    public double? OdometerKm => _odometer;

    /// <summary>Whether the car was on the charger, as far as the readings so far say.</summary>
    public bool IsCharging => _charging;

    /// <summary>What one reading adds.</summary>
    /// <param name="Percent">Points of the battery used since the reading before; below zero for what regeneration put back.</param>
    /// <param name="Unseen">Whether the car drove a stretch whose use a charge hides, so a total over it is not the whole.</param>
    public readonly record struct Step(double Percent, bool Unseen);

    /// <summary>
    /// Readings in arrival order without the polls sent again: those stamped older than one before
    /// them.
    /// </summary>
    public static IEnumerable<T> WithoutReplays<T>(IEnumerable<T> readings, Func<T, DateTime?> pollAt)
    {
        DateTime? newest = null;
        foreach (var reading in readings)
        {
            var stamp = pollAt(reading);
            if (stamp < newest) continue;
            newest = stamp ?? newest;
            yield return reading;
        }
    }

    /// <summary>
    /// Takes in one reading, any part of which may be missing. Null without a state of charge, or
    /// without one before it to compare with. A gateway or broker that starts again sends old polls
    /// again in new rows: <paramref name="pollAt"/>, the poll's own stamp
    /// (<c>LastChargeStateAt</c>), tells those, and they are left out.
    /// </summary>
    public Step? Add(double? odometerKm, double? socPercent, bool? charging, DateTime? pollAt = null)
    {
        if (pollAt < _newestPollAt) return null;
        _newestPollAt = pollAt ?? _newestPollAt;
        if (odometerKm is { } km && double.IsFinite(km)) _odometer = km;
        // A car that moved is off the charger, whether a reading said so or not.
        _charging = charging ?? (_charging && !(_odometer > _socOdometer));
        if (socPercent is not { } soc || !double.IsFinite(soc)) return null;

        var step = _soc is { } before ? Compare(before, soc) : (Step?)null;
        if (step is null) _lowest = soc;
        _soc = soc;
        _socOdometer = _odometer;
        _socCharging = _charging;
        return step;
    }

    private Step Compare(double before, double soc)
    {
        var movedKm = _odometer - _socOdometer ?? 0;

        if (_charging || _socCharging)
        {
            _lowest = soc;
            // On the way to the charger or away from it, a fall is use all the same.
            var used = _charging != _socCharging ? Math.Max(before - soc, 0) : 0;
            return new(used, movedKm > UnseenKm);
        }

        if (movedKm != 0)
        {
            _lowest = soc;
            if (IsUnseenCharge(soc - before, movedKm)) return new(0, movedKm > UnseenKm);
            return new(before - soc, movedKm > LongGapKm && before - soc < movedKm * LeastPercentPerKm);
        }

        if (DistanceSinceCharge.IsCharge(_lowest, soc))
        {
            // A charge no reading caught. The part of the climb already taken for regeneration was
            // the charge too, so it is put back.
            var undone = before - _lowest;
            _lowest = soc;
            return new(undone, false);
        }

        _lowest = Math.Min(_lowest, soc);
        return new(before - soc, false);
    }

    private static bool IsUnseenCharge(double climb, double movedKm) =>
        climb >= UnseenChargePercent
        || (climb >= DistanceSinceCharge.MinimumSocRisePercent && climb > movedKm * MostRegenerationPercentPerKm);

    /// <summary>
    /// Points of the battery as kWh, on the capacity the car counts its own energy on, so the figure
    /// is scaled to the real pack the way a counter is. Null without that capacity.
    /// </summary>
    public static double? Kwh(double percent, double? capacityKwh) =>
        capacityKwh is > 0 and { } capacity && double.IsFinite(capacity)
            ? Math.Round(Math.Max(percent, 0) * capacity / 100, 2)
            : null;
}
