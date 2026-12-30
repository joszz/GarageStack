using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Folds a period of telemetry into one <see cref="DailyStat"/> per local day, from every reading
/// rather than a sample of them, so a day's counter total is exact however long the period. Fed in
/// arrival order: a day's counter readings are read as they came.
/// <para>
/// For a car that does not count its days, a day gets what the odometer gained
/// (<paramref name="distanceFromOdometer"/>) and what the battery lost
/// (<paramref name="energyFromBattery"/>). A car that does count gets its counters and nothing else: a
/// day they are missing from stays without a figure.
/// </para>
/// </summary>
/// <param name="zone">The time zone whose days are counted.</param>
/// <param name="from">The first day.</param>
/// <param name="to">The last day.</param>
/// <param name="today">The day that is still running.</param>
/// <param name="distanceFromOdometer">Whether the car sends no distance counter for the day.</param>
/// <param name="energyFromBattery">
/// Whether the battery says what the car used: on a BEV only. A plain hybrid's counter holds fuel, and
/// a plug-in hybrid's engine charges the battery on the way.
/// </param>
public sealed class DailyStatsBuilder(
    TimeZoneInfo zone, DateOnly from, DateOnly to, DateOnly today,
    bool distanceFromOdometer = false, bool energyFromBattery = false)
{
    // A reading below this is taken for a counter reset rather than noise.
    private const double ResetNoiseFloor = 0.05;

    // A reading below this fraction of the running peak is taken for a counter reset.
    private const double ResetPeakFraction = 0.05;

    // Set once the distance counter started again, until the energy counter is seen to do so too.
    private bool _distanceRestarted;

    private readonly Dictionary<DateOnly, Day> _days = [];

    // The since-last-charge reading before the one being added, across days, so a day's share of
    // that counter includes what it rose by while the car slept since the day before.
    private double? _lastSinceCharge;

    private readonly OutsideTemperatureFilter _outside = new();

    // The last odometer reading so far, across days, so a day's distance can be checked against
    // what the odometer gained from the reading before it.
    private double? _lastOdometer;

    // The last reading of each day counter so far, across days: what a day's first readings can
    // still hold of the day before.
    private double? _lastCounter, _lastDistance;

    // What the battery lost, across days as well, and the capacity its points are counted on.
    private readonly BatteryUse _battery = new();
    private double? _capacity;

    private sealed class Mean
    {
        private double _sum;
        private int _count;

        public void Add(double? value)
        {
            if (value is not { } v || !double.IsFinite(v)) return;
            _sum += v;
            _count++;
        }

        public double? Value => _count > 0 ? _sum / _count : null;
    }

    private sealed class Lowest
    {
        public double? Value { get; private set; }

        public void Add(double? value)
        {
            if (value is not { } v || !double.IsFinite(v)) return;
            if (Value is not { } low || v < low) Value = v;
        }
    }

    private sealed class Highest
    {
        public double? Value { get; private set; }

        public void Add(double? value)
        {
            if (value is not { } v || !double.IsFinite(v)) return;
            if (Value is not { } high || v > high) Value = v;
        }
    }

    private sealed class Day
    {
        public readonly Mean EvSoc = new(), Fuel = new(), FrontLeft = new(), FrontRight = new(),
            RearLeft = new(), RearRight = new(), Outside = new();

        // The 12 V battery parked: driving, the DC-DC converter holds it near 14 V (see DailyStat).
        public readonly Lowest VoltageParked = new();
        public readonly Lowest OutsideLow = new();
        public readonly Highest OutsideHigh = new(), InsideHigh = new();
        public readonly List<double> Counter = [], Distance = [];
        public readonly EnergyCheck Energy = new();

        // The odometer before the day's first reading, and its last reading of the day.
        public double? OdometerStart, OdometerEnd;

        // The day counters before the day's first reading.
        public double? CounterBefore, DistanceBefore;

        // Points of the battery used, or null without two readings to compare, and whether a charge
        // hid part of it.
        public double? BatteryPercent;
        public bool BatteryUnseen;

        // The energy readings that came lower after the distance counter had started again.
        public readonly HashSet<int> CounterRestarts = [];

        /// <summary>
        /// The day's distance counter total, checked against the odometer as <see cref="DayDistance"/>
        /// checks the dashboard's. A car that keeps its distance since delivery in that counter
        /// (issue #573) otherwise adds its whole odometer to every day of the period (issue #570).
        /// The window is the day itself rather than two: a total the counter still held from the day
        /// before is that day's distance, counted there already. A day without an odometer reading
        /// of its own (polled for its charge status only) is checked against the last one before
        /// it, since a car that drove got its status polled.
        /// </summary>
        public double? CheckedDistance(double? counterKm)
        {
            if (counterKm is not { } counter || OdometerStart is not { } start) return counterKm;
            var end = OdometerEnd ?? start;
            return DayDistance.IsBeyondOdometer(counter, end, start) ? DayDistance.FromOdometer(end, start) : counter;
        }

        /// <summary>What the odometer gained over the day, for a car without a distance counter.</summary>
        public double? OdometerGain => OdometerEnd is { } end ? DayDistance.FromOdometer(end, OdometerStart) : null;
    }

    /// <summary>The UTC instants the local days from <paramref name="first"/> to <paramref name="last"/> span, end exclusive.</summary>
    public static (DateTime Start, DateTime End) UtcRange(DateOnly first, DateOnly last, TimeZoneInfo zone) =>
        (ZoneTime.StartOfDay(first, zone), ZoneTime.StartOfDay(last.AddDays(1), zone));

    /// <summary>
    /// Folds one reading into its day. A reading from before the period only carries its
    /// since-last-charge and odometer values forward, so the first day's share of that counter and
    /// its distance check can start from them; the repository passes the last of each before the
    /// period for that.
    /// </summary>
    public void Add(TelemetryHistoryPoint reading)
    {
        var utc = DateTime.SpecifyKind(reading.RecordedAt, DateTimeKind.Utc);
        var date = ZoneTime.DateOf(utc, zone);
        var since = reading.PowerUsageSinceLastCharge is { } s && double.IsFinite(s) ? s : (double?)null;
        var odometer = reading.OdometerKm is { } o && double.IsFinite(o) ? o : (double?)null;
        var counter = reading.PowerUsageOfDay is { } c && double.IsFinite(c) ? c : (double?)null;
        var distance = reading.MileageOfTheDay is { } m && double.IsFinite(m) ? m : (double?)null;
        _capacity = reading.HvTotalCapacityKwh ?? _capacity;
        var use = energyFromBattery
            ? _battery.Add(odometer, reading.EvSocPercent, reading.IsCharging, reading.LastChargeStateAt)
            : null;
        var outside = _outside.Measured(reading.ExteriorTemperature, reading.EngineRunning);
        if (date < from)
        {
            _lastSinceCharge = since ?? _lastSinceCharge;
            _lastOdometer = odometer ?? _lastOdometer;
            _lastCounter = counter ?? _lastCounter;
            _lastDistance = distance ?? _lastDistance;
            return;
        }
        if (date > to) return;

        if (!_days.TryGetValue(date, out var day))
        {
            _days[date] = day = new Day
            {
                OdometerStart = _lastOdometer,
                CounterBefore = _lastCounter,
                DistanceBefore = _lastDistance,
            };
        }
        // Without a reading before the day (a fresh install), its first one starts it.
        day.OdometerStart ??= odometer;
        if (odometer is not null) day.OdometerEnd = odometer;
        _lastOdometer = odometer ?? _lastOdometer;
        day.Energy.Add(counter, since, _lastSinceCharge, reading.IsCharging == true);
        _lastSinceCharge = since ?? _lastSinceCharge;
        if (use is { } step)
        {
            day.BatteryPercent = (day.BatteryPercent ?? 0) + step.Percent;
            day.BatteryUnseen |= step.Unseen;
        }
        day.EvSoc.Add(reading.EvSocPercent);
        day.Fuel.Add(reading.FuelLevelPercent);
        day.FrontLeft.Add(reading.TyrePressureFrontLeft);
        day.FrontRight.Add(reading.TyrePressureFrontRight);
        day.RearLeft.Add(reading.TyrePressureRearLeft);
        day.RearRight.Add(reading.TyrePressureRearRight);
        if (reading.EngineRunning == false) day.VoltageParked.Add(reading.BatteryVoltage);
        day.Outside.Add(outside);
        day.OutsideLow.Add(outside);
        day.OutsideHigh.Add(outside);
        day.InsideHigh.Add(reading.InteriorTemperature);
        if (distance is { } driven)
        {
            if (_lastDistance is { } lastDriven && IsCounterReset(lastDriven, lastDriven, driven, mayFall: false)) _distanceRestarted = true;
            day.Distance.Add(driven);
        }
        if (counter is { } used)
        {
            if (_distanceRestarted && used < _lastCounter)
            {
                day.CounterRestarts.Add(day.Counter.Count);
                _distanceRestarted = false;
            }
            day.Counter.Add(used);
        }
        _lastCounter = counter ?? _lastCounter;
        _lastDistance = distance ?? _lastDistance;
    }

    /// <summary>Every day of the period up to today, a day without readings included, oldest first.</summary>
    public IReadOnlyList<DailyStat> Build()
    {
        var last = to < today ? to : today;
        var stats = new List<DailyStat>();
        for (var date = from; date <= last; date = date.AddDays(1))
        {
            if (!_days.TryGetValue(date, out var day))
            {
                stats.Add(new DailyStat(date, null, null, null, null, null, null, null, null));
                continue;
            }
            var counter = CounterTotal(day.Counter, date == today, day.CounterBefore, day.CounterRestarts);
            if (day.Counter.Count == 0 && energyFromBattery && day is { BatteryPercent: { } percent, BatteryUnseen: false })
                counter = BatteryUse.Kwh(percent, _capacity);
            // The distance counter resets with the energy counter, so it is read the same way. A
            // parked day reads 0 rather than null: its energy is standby use, part of the total.
            var distance = day.CheckedDistance(DistanceTotal(day.Distance, date == today, day.DistanceBefore));
            if (distanceFromOdometer) distance ??= day.OdometerGain;
            var energyUnknown = distanceFromOdometer && counter is null && distance > 0;
            stats.Add(new DailyStat(date, day.EvSoc.Value, day.Fuel.Value, day.FrontLeft.Value, day.FrontRight.Value,
                day.RearLeft.Value, day.RearRight.Value, day.VoltageParked.Value, counter,
                day.Energy.SinceChargeTotal, day.Energy.IsUnbacked(counter), distance, day.Outside.Value,
                energyUnknown, day.OutsideLow.Value, day.OutsideHigh.Value, day.InsideHigh.Value));
        }
        return stats;
    }

    /// <summary>
    /// One day of the two energy counters side by side. Both come out of the same charge status
    /// message, so on a sound car the day counter rises with the since-last-charge counter. The
    /// MG ZS EV in issue #551 does not: its day counter gains 33 to 35 kWh at some polls while the
    /// car is parked, with the battery's charge and the since-last-charge counter unmoved, which
    /// added up to 134 kWh on a 4 km day. The since-last-charge counter on that car matches the
    /// state of charge drop to the hundredth, so it is the one to check against.
    /// </summary>
    private sealed class EnergyCheck
    {
        // The since-last-charge counter halving, and by more than this, is a charge resetting it
        // rather than regenerative braking taking a little back.
        private const double SinceResetFloor = 0.5;

        // How far the day counter may rise beyond the since-last-charge counter: a margin for
        // rounding, on top of the battery counter's own rise for the regeneration it nets out
        // and the day counter may not.
        private const double Margin = 1.0;

        // The most a day counter may hold, as a multiple of the highest since-last-charge reading
        // of a day without a charge, before the margin: the day's use is part of what left the
        // battery since its last charge, with room for regeneration again.
        private const double SincePeakFactor = 1.5;

        private (double Counter, double Since)? _lastPair;
        private double _runCounter, _runSince, _backed, _unbacked, _sinceTotal, _sincePeak;
        private bool _sinceSeen, _charged;

        /// <summary>What the since-last-charge counter says the day used, or null without a reading of it.</summary>
        public double? SinceChargeTotal => _sinceSeen ? Math.Round(Math.Max(_sinceTotal, 0), 2) : null;

        public static bool IsSinceReset(double before, double after) =>
            after < before / 2 && before - after > SinceResetFloor;

        public void Add(double? counter, double? since, double? previousSince, bool charging)
        {
            if (charging) _charged = true;
            if (since is not { } s) return;

            _sinceSeen = true;
            _sincePeak = Math.Max(_sincePeak, s);
            if (previousSince is { } p)
            {
                // After a charge the counter starts again from zero, so all of it is new use.
                if (IsSinceReset(p, s))
                {
                    _charged = true;
                    _sinceTotal += s;
                }
                else
                {
                    _sinceTotal += s - p;
                }
            }

            if (counter is not { } c) return;
            if (_lastPair is { } last)
            {
                if (c < last.Counter - ResetNoiseFloor || IsSinceReset(last.Since, s))
                {
                    CloseRun();
                }
                else
                {
                    _runCounter += c - last.Counter;
                    _runSince += s - last.Since;
                }
            }
            _lastPair = (c, s);
        }

        // A run is a stretch in which neither counter reset, so their rises compare like for like.
        // Comparing whole runs rather than single steps leaves room for one counter updating a
        // poll before the other.
        private void CloseRun()
        {
            var since = Math.Max(_runSince, 0);
            _backed += since;
            _unbacked += Math.Max(_runCounter - since, 0);
            _runCounter = _runSince = 0;
        }

        /// <summary>
        /// Whether the day counter rose by more than the since-last-charge counter allows, judged
        /// on its rises within the day, or, for a day without a charge, on its total against the
        /// energy that had left the battery since the last one.
        /// </summary>
        public bool IsUnbacked(double? counterTotal)
        {
            CloseRun();
            if (_unbacked > Math.Max(Margin, _backed)) return true;
            return !_charged && _sinceSeen && counterTotal is { } total && total > _sincePeak * SincePeakFactor + Margin;
        }
    }

    /// <summary>
    /// One day's total from its cumulative counter readings, oldest first. A counter that only rose
    /// gives a finished day its peak, and today the rise since its first reading: until the car
    /// resets it, it can still hold yesterday's total.
    /// <para>
    /// The car resets the counter at midnight, and an MG4 at every charge as well, so a day charged
    /// at noon holds two totals or more. Each stretch between resets then counts for its own peak,
    /// the first one without what the counter still held from <paramref name="before"/>.
    /// </para>
    /// </summary>
    /// <param name="readings">The day's readings.</param>
    /// <param name="isPartialDay">Whether the day is still running.</param>
    /// <param name="before">The last reading before the day, or null without one.</param>
    /// <param name="restarts">
    /// The readings before which the distance counter started again. By the first poll after a charge
    /// the car may have driven on, so the counter need not read next to nothing; but energy also falls
    /// by itself, down a long hill, and only the distance tells the two apart. Null for a counter that
    /// never falls by itself.
    /// </param>
    public static double? CounterTotal(
        IReadOnlyList<double> readings, bool isPartialDay, double? before = null, IReadOnlySet<int>? restarts = null)
    {
        if (readings.Count == 0) return null;

        bool MayFall(int i) => restarts is not null && !restarts.Contains(i);
        var finished = 0.0;
        var peak = readings[0];
        var reset = false;
        // Where the first stretch starts. Without a reading before it, today's first one is taken to
        // be yesterday's total still, and a finished day's to be its own.
        var start = before is { } held ? (IsCounterReset(held, held, readings[0], MayFall(0)) ? 0 : Math.Min(held, readings[0]))
            : isPartialDay ? readings[0] : 0;
        for (var i = 1; i < readings.Count; i++)
        {
            if (!IsCounterReset(readings[i - 1], peak, readings[i], MayFall(i)))
            {
                peak = Math.Max(peak, readings[i]);
                continue;
            }
            finished += reset ? peak : peak - start;
            reset = true;
            peak = readings[i];
        }

        // A parked day whose counter only ever held the day before's total used nothing of its own.
        if (!reset && !isPartialDay) return readings.All(r => r == before) ? 0 : peak;
        // Rounded as the counters are, or adding them up would show 13.100000000000001.
        var total = reset ? Math.Round(finished + peak, 2)
            : before is null ? peak - readings.Min()
            : Math.Round(peak - start, 2);
        return total > 0 || !isPartialDay ? total : null;
    }

    private static bool IsCounterReset(double last, double peak, double next, bool mayFall) =>
        next < last
        && (next < Math.Max(peak * ResetPeakFraction, ResetNoiseFloor)
            || (!mayFall && EnergyCheck.IsSinceReset(last, next)));

    /// <summary>
    /// One day's distance off the distance-of-the-day counter, read as <see cref="CounterTotal"/>
    /// reads the energy counter, except that today without driving yet is 0 km rather than nothing.
    /// </summary>
    public static double? DistanceTotal(IReadOnlyList<double> readings, bool isPartialDay, double? before = null) =>
        readings.Count == 0 ? null : CounterTotal(readings, isPartialDay, before) ?? 0;
}
