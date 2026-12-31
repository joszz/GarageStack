using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace GarageStack.Data.Repositories;

// logger/cache are optional (DI always supplies both) so existing tests can keep
// constructing this directly with just a DbContext. time is the clock "the last week" and
// "today" are measured by: the system's, or a test's fixed one.
public class TelemetryRepository(
    AppDbContext db,
    ILogger<TelemetryRepository>? logger = null,
    IMemoryCache? cache = null,
    TimeProvider? time = null) : ITelemetryRepository
{
    private DateTime UtcNow => (time ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    // The car resets its counters at its own midnight, so the day is the one on the server's clock.
    private DateTime TodayStart
    {
        get
        {
            var zone = (time ?? TimeProvider.System).LocalTimeZone;
            return ZoneTime.StartOfDay(ZoneTime.DateOf(UtcNow, zone), zone);
        }
    }

    // GetMergedLatestAsync scans up to 200 rows (plus a few fallback queries) and runs on
    // every /status, /widget/status and SignalR-broadcast call. A write
    // (AddAsync/MergeIntoAsync) always invalidates the entry immediately via NotifyUpdatedAsync,
    // so this short TTL only bounds staleness for the rare case nothing has written new
    // telemetry at all - its real job is absorbing bursts of reads between writes (multiple
    // browser tabs, homepage widget polling, etc).
    private static readonly TimeSpan MergedLatestCacheTtl = TimeSpan.FromSeconds(5);

    private static string LatestCacheKey(int vehicleId) => $"telemetry-latest/{vehicleId}";

    // Defensive cap on raw row counts for GetGpsFixesAsync. Endpoints already cap
    // the requestable window to 90 days, the trip recorder reads a week at a time, and GPS rows
    // arrive roughly once/minute while driving, so this is far above any realistic heavy-user
    // volume - it exists purely to bound worst-case memory rather than to affect normal queries.
    private const int MaxRawRowsPerQuery = 200_000;

    /// <summary>
    /// Builds "any of these fields is set" as an expression tree EF can translate to SQL.
    /// Non-nullable properties are left out: they always have a value, so they say nothing about
    /// whether a row carries telemetry.
    /// </summary>
    private static Expression<Func<TelemetrySnapshot, bool>> AnyFieldSet(IEnumerable<PropertyInfo> properties)
    {
        var snapshot = Expression.Parameter(typeof(TelemetrySnapshot), "s");
        var conditions = properties
            .Where(p => !p.PropertyType.IsValueType || Nullable.GetUnderlyingType(p.PropertyType) is not null)
            .Select(p => (Expression)Expression.NotEqual(
                Expression.Property(snapshot, p),
                Expression.Constant(null, p.PropertyType)));

        return Expression.Lambda<Func<TelemetrySnapshot, bool>>(
            conditions.Aggregate(Expression.OrElse), snapshot);
    }

    // Daily counters reset at local midnight - a stale value from a prior day must not be carried
    // forward into "today's" merged snapshot, so these two are merged with an extra date guard.
    private static readonly HashSet<string> DailyCounterFields =
    [
        nameof(TelemetrySnapshot.MileageOfTheDay), nameof(TelemetrySnapshot.PowerUsageOfDay),
    ];

    // A row is worth reading when any mergeable field carries a value. Derived from the model for
    // the same reason the merge loops are: hand-listing seventy fields here means a new telemetry
    // field is silently treated as empty until someone remembers to add it.
    private static readonly Expression<Func<TelemetrySnapshot, bool>> HasData =
        AnyFieldSet(TelemetryFields.Mergeable);

    // Chart history excludes GPS-only rows: latitude/longitude arrive every minute during driving
    // and inflate the row count, causing the stride downsampler to skip the sparser fuel/EV/kWh
    // rows. GPS data for routes belongs to the trips endpoint, not chart history. The fields that
    // count are exactly the ones TelemetryHistoryPoint carries, read from that type so the two
    // cannot drift apart, bar the ones it reads along without selecting rows by them.
    private static readonly Expression<Func<TelemetrySnapshot, bool>> HasChartData =
        AnyFieldSet(typeof(TelemetryHistoryPoint)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => !TelemetryHistoryPoint.ReadAlongOnly.Contains(p.Name))
            .Select(p => typeof(TelemetrySnapshot).GetProperty(p.Name)
                ?? throw new InvalidOperationException(
                    $"TelemetryHistoryPoint.{p.Name} has no matching TelemetrySnapshot property.")));

    public async Task<long> AddAsync(TelemetrySnapshot snapshot, CancellationToken ct = default)
    {
        db.TelemetrySnapshots.Add(snapshot);
        await db.SaveChangesAsync(ct);
        await NotifyUpdatedAsync(snapshot.VehicleId, ct);
        return snapshot.Id;
    }

    public async Task MergeIntoAsync(long rowId, TelemetrySnapshot patch, CancellationToken ct = default)
    {
        // Every MQTT message of a poll lands here, so the row is not read first: a stand-in with
        // only its key is attached, the patch's fields are set on it, and the UPDATE writes exactly
        // those (last write wins per field). Every telemetry field is nullable, so a field the
        // stand-in leaves empty is one the patch did not carry, and stays as the row has it.
        var row = db.TelemetrySnapshots.Local.FirstOrDefault(s => s.Id == rowId);
        if (row is null)
        {
            row = new TelemetrySnapshot { Id = rowId, VehicleId = patch.VehicleId };
            db.TelemetrySnapshots.Attach(row);
        }
        TelemetryFields.ApplyNonNullFields(row, patch);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The row is gone (nothing deletes recent telemetry, but a merge must never lose a
            // message): the patch becomes a row of its own.
            db.Entry(row).State = EntityState.Detached;
            db.TelemetrySnapshots.Add(patch);
            await db.SaveChangesAsync(ct);
        }

        await NotifyUpdatedAsync(patch.VehicleId, ct);
    }

    private async Task NotifyUpdatedAsync(int vehicleId, CancellationToken ct)
    {
        // Always invalidate, relational or not - GetMergedLatestAsync's cache must never
        // outlive the write that just happened, since TelemetryNotificationService reads
        // through this same cache to build the "live" SignalR broadcast.
        cache?.Remove(LatestCacheKey(vehicleId));
        cache?.Remove(BatteryUseTodayCacheKey(vehicleId));

        try
        {
            await db.Database.NotifyAsync(PgChannels.TelemetryUpdated, vehicleId.ToString(), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The telemetry row itself is already saved at this point, so this only means
            // live SignalR/dashboard updates are delayed until the next poll, not data loss.
            logger?.LogWarning(ex, "Failed to notify telemetry_updated for vehicleId={VehicleId}", vehicleId);
        }
    }

    public async Task<TelemetrySnapshot?> GetMergedLatestAsync(int vehicleId, CancellationToken ct = default)
    {
        var cacheKey = LatestCacheKey(vehicleId);
        if (cache is not null && cache.TryGetValue(cacheKey, out TelemetrySnapshot? cached))
            return cached;

        var since = UtcNow.AddDays(-7);
        var rows = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt >= since)
            .Where(HasData)
            .OrderByDescending(s => s.RecordedAt)
            .Take(200)
            .ToListAsync(ct);

        if (rows.Count == 0) return null;

        var todayStart = TodayStart;
        var merged = new TelemetrySnapshot { VehicleId = vehicleId, RecordedAt = rows[0].RecordedAt };
        foreach (var row in rows)
        {
            TelemetryFields.ApplyFirstNonNullFields(merged, row, skip: DailyCounterFields);

            // Daily counters are only meaningful from today - don't carry yesterday's values forward
            if (row.RecordedAt >= todayStart)
            {
                merged.MileageOfTheDay ??= row.MileageOfTheDay;
                merged.PowerUsageOfDay ??= row.PowerUsageOfDay;
            }
        }

        if (merged.MileageOfTheDay is > 0 && merged.OdometerKm is { } odometer)
            merged.MileageOfTheDay = await CheckDayDistanceAsync(vehicleId, merged.MileageOfTheDay.Value, odometer, todayStart, ct);

        // If the MG API still reports a journey distance but the engine is off,
        // the trip has ended and the firmware just hasn't cleared the field yet.
        // The 5-minute guard on speed handles the red-light case (speed=0 but
        // engine still running - no EngineRunning row arrives during a stop).
        if (merged.CurrentJourneyDistance is > 0)
        {
            var lastSpeedRow = rows.FirstOrDefault(r => r.Speed != null);
            var engineOff = merged.EngineRunning == false;
            var stationary = lastSpeedRow is { Speed: <= 0 } && UtcNow - lastSpeedRow.RecordedAt > TripSegmenter.ParkThreshold;
            if (engineOff || stationary)
                merged.CurrentJourneyDistance = null;
        }

        // GPS rows are sparse: the 200-row window may be filled with non-location
        // topics published while the car is parked. Fall back to the most recent
        // row that has coordinates - the partial index makes this cheap.
        if (merged.Latitude == null)
        {
            var loc = await GetLatestPositionAsync(vehicleId, ct);
            if (loc != null)
            {
                merged.Latitude = loc.Latitude;
                merged.Longitude = loc.Longitude;
                merged.Heading ??= loc.Heading;
            }
        }

        // Charging/heating schedule fields are set only when the user changes a schedule
        // and may not appear in the most-recent 200 rows. Fall back to the last row
        // that holds any scheduling data so the dashboard keeps showing those cards.
        if (merged.ChargingScheduleMode == null && merged.ChargingScheduleStartTime == null
            && merged.BatteryHeatingScheduleMode == null && merged.BatteryHeatingScheduleStartTime == null)
        {
            var sched = await db.TelemetrySnapshots
                .Where(s => s.VehicleId == vehicleId
                    && (s.ChargingScheduleMode != null || s.ChargingScheduleStartTime != null
                        || s.ChargingScheduleEndTime != null || s.BatteryHeatingScheduleMode != null
                        || s.BatteryHeatingScheduleStartTime != null))
                .OrderByDescending(s => s.RecordedAt)
                .Select(s => new
                {
                    s.ChargingScheduleMode,
                    s.ChargingScheduleStartTime,
                    s.ChargingScheduleEndTime,
                    s.BatteryHeatingScheduleMode,
                    s.BatteryHeatingScheduleStartTime,
                })
                .FirstOrDefaultAsync(ct);

            if (sched != null)
            {
                merged.ChargingScheduleMode ??= sched.ChargingScheduleMode;
                merged.ChargingScheduleStartTime ??= sched.ChargingScheduleStartTime;
                merged.ChargingScheduleEndTime ??= sched.ChargingScheduleEndTime;
                merged.BatteryHeatingScheduleMode ??= sched.BatteryHeatingScheduleMode;
                merged.BatteryHeatingScheduleStartTime ??= sched.BatteryHeatingScheduleStartTime;
            }
        }

        cache?.Set(cacheKey, merged, MergedLatestCacheTtl);
        return merged;
    }

    public async Task<TelemetrySnapshot?> GetCurrentStateAsync(int vehicleId, CancellationToken ct = default)
    {
        var merged = await GetMergedLatestAsync(vehicleId, ct);
        if (merged is null) return null;

        // What is worked out goes on a copy, so the merged state the cache holds stays what the
        // readings say.
        TelemetrySnapshot? current = null;

        // Only for a car that never sends a counter. One that does and has not yet today, or left it
        // out of a poll, keeps showing nothing until it reports, as its own figure is on its way.
        var missing = merged is { MileageOfTheDay: not null, PowerUsageOfDay: not null, PowerUsageSinceLastCharge: not null }
            ? MissingCounters.None
            : await GetMissingCountersAsync(vehicleId, ct);

        // Not every car reports the distance since its last charge, and some report the distance since
        // delivery in its place. Then it is the odometer now less the odometer where the last charge
        // ended, which the readings hold.
        if (merged is { OdometerKm: { } odometerNow })
        {
            var charge = await GetLastChargeAsync(vehicleId, ct);
            if (DistanceSinceCharge.Between(odometerNow, charge.OdometerKm) is { } distance &&
                DistanceSinceCharge.UseOdometer(merged.MileageSinceLastCharge, distance))
            {
                current = merged.Clone();
                current.MileageSinceLastCharge = distance;
                current.MileageSinceLastChargeCalculated = true;
            }

            // The energy since that charge in the same way: what the battery held after it, less what
            // it holds now.
            if (missing.SinceChargeEnergy && merged is { PowerUsageSinceLastCharge: null, EvSocPercent: { } socNow } &&
                charge.SocPercentAfter is { } socAfter &&
                BatteryUse.Kwh(socAfter - socNow, merged.HvTotalCapacityKwh) is { } usedSince)
            {
                current ??= merged.Clone();
                current.PowerUsageSinceLastCharge = usedSince;
                current.PowerUsageSinceLastChargeCalculated = true;
            }

            // Nor does every car count its day. The odometer's gain since midnight is that distance.
            if (missing.DayDistance && merged.MileageOfTheDay is null &&
                await GetDistanceSinceAsync(vehicleId, odometerNow, TodayStart, ct) is { } today)
            {
                current ??= merged.Clone();
                current.MileageOfTheDay = today;
                current.MileageOfTheDayCalculated = true;
            }
        }

        // And what the battery lost since midnight is the day's energy.
        if (missing.DayEnergy && merged is { PowerUsageOfDay: null, HvTotalCapacityKwh: > 0 } &&
            await GetBatteryUseTodayAsync(vehicleId, ct) is { } usedPercent &&
            BatteryUse.Kwh(usedPercent, merged.HvTotalCapacityKwh) is { } usedToday)
        {
            current ??= merged.Clone();
            current.PowerUsageOfDay = usedToday;
            current.PowerUsageOfDayCalculated = true;
        }

        // A car that reports its rated electric range rather than a live one gets it worked out
        // from the state of charge.
        if (merged is { ElectricRangeKm: { } rangeKm, EvSocPercent: { } soc } &&
            await ReportsRatedElectricRangeAsync(vehicleId, ct))
        {
            current ??= merged.Clone();
            current.ElectricRangeKm = RatedElectricRange.Estimate(rangeKm, soc);
            current.ElectricRangeEstimated = true;
        }

        // Some cars send 0 outside while parked without having measured it. The reading before it can
        // be hours old, so none is shown rather than that one.
        if (merged.ExteriorTemperature == 0 && !await db.TelemetrySnapshots.IsOutsideZeroMeasuredAsync(vehicleId, ct))
        {
            current ??= merged.Clone();
            current.ExteriorTemperature = null;
            current.ExteriorTemperatureUnmeasured = true;
        }

        if (merged.BatteryVoltage is not null &&
            AuxBattery.SustainedVoltage(await GetAuxBatteryReadingsAsync(vehicleId, ct)) is { } sustained)
        {
            current ??= merged.Clone();
            current.BatteryVoltageSustained = sustained;
        }

        return current ?? merged;
    }

    // The newest polls that carry the 12V battery's voltage, newest first. Only its columns: this
    // runs on every status read.
    private async Task<IReadOnlyList<AuxBatteryReading>> GetAuxBatteryReadingsAsync(int vehicleId, CancellationToken ct)
    {
        var rows = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.BatteryVoltage != null)
            .OrderByDescending(s => s.RecordedAt)
            .Take(ParkedProblem.ReadingsToWeigh * RowsPerPoll)
            .Select(s => new { s.RecordedAt, s.LastVehicleStateAt, s.BatteryVoltage })
            .ToListAsync(ct);

        return [.. NewestPolls(rows, r => r.RecordedAt, r => r.LastVehicleStateAt, ParkedProblem.ReadingsToWeigh)
            .Select(r => new AuxBatteryReading(r.RecordedAt, r.BatteryVoltage))];
    }

    private sealed record RatedRangeAnswer(bool IsRated);

    // Kept for RatedElectricRange.CacheFor: one aggregate over a week of readings, asked on every
    // /status read otherwise.
    private async Task<bool> ReportsRatedElectricRangeAsync(int vehicleId, CancellationToken ct)
    {
        var key = $"rated-electric-range/{vehicleId}";
        if (cache?.TryGetValue(key, out RatedRangeAnswer? known) == true && known is not null) return known.IsRated;

        var since = UtcNow - RatedElectricRange.Lookback;
        var spread = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt >= since &&
                        s.ElectricRangeKm != null && s.EvSocPercent != null)
            .GroupBy(s => s.VehicleId)
            .Select(g => new RatedElectricRange.Spread(
                g.Min(s => s.ElectricRangeKm!.Value), g.Max(s => s.ElectricRangeKm!.Value),
                g.Min(s => s.EvSocPercent!.Value), g.Max(s => s.EvSocPercent!.Value)))
            .SingleOrDefaultAsync(ct);

        var rated = RatedElectricRange.IsRated(spread);
        cache?.Set(key, new RatedRangeAnswer(rated), RatedElectricRange.CacheFor);
        return rated;
    }

    // The setting wins over what the car's configuration says, as everywhere else.
    private async Task<string?> GetDrivetrainAsync(int vehicleId, CancellationToken ct) =>
        await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == vehicleId, ct) is { } vehicle
            ? vehicle.Settings?.VehicleType ?? VehicleTypeHelper.GetVehicleType(vehicle)
            : null;

    /// <summary>
    /// The counters a car never sends and GarageStack works out instead. None of them for a car that
    /// counts, whatever a single day or poll of it lacks.
    /// </summary>
    private sealed record MissingCounters(bool DayDistance, bool DayEnergy, bool SinceChargeEnergy)
    {
        public static readonly MissingCounters None = new(false, false, false);
    }

    private async Task<MissingCounters> GetMissingCountersAsync(int vehicleId, CancellationToken ct)
    {
        var unsent = await GetUnsentCountersAsync(vehicleId, ct);
        if (unsent == MissingCounters.None) return unsent;

        // Energy is read off the battery on a BEV only (see DailyStatsBuilder). There the day's two
        // figures are worked out together or not at all: an MG4 starts its day counters again at every
        // charge, so one of them counted and the other worked out would not be the same driving.
        if (await GetDrivetrainAsync(vehicleId, ct) != "bev") return new(unsent.DayDistance, false, false);
        var neither = unsent is { DayDistance: true, DayEnergy: true };
        return new(neither, neither, unsent.SinceChargeEnergy);
    }

    // The counters come in the charge poll, with the battery's capacity, so these are the polls that
    // could have held one. Enough of them to cover weeks of a parked car and hours of driving.
    private const int ChargePollsCompared = 500;

    // A car that counts goes on counting. One that seems not to may only be new here: its first polls
    // are still coming in.
    private static readonly TimeSpan CountsCacheTtl = TimeSpan.FromHours(1);
    private static readonly TimeSpan UnsentCountersCacheTtl = TimeSpan.FromMinutes(1);

    // The counters none of the car's latest charge polls held.
    private async Task<MissingCounters> GetUnsentCountersAsync(int vehicleId, CancellationToken ct)
    {
        var key = $"unsent-counters/{vehicleId}";
        if (cache?.TryGetValue(key, out MissingCounters? known) == true && known is not null) return known;

        var polls = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.HvTotalCapacityKwh != null)
            .OrderByDescending(s => s.RecordedAt)
            .Take(ChargePollsCompared)
            .Select(s => new
            {
                DayDistance = s.MileageOfTheDay != null,
                DayEnergy = s.PowerUsageOfDay != null,
                SinceChargeEnergy = s.PowerUsageSinceLastCharge != null,
            })
            .ToListAsync(ct);
        // Without a charge poll nothing says what the car counts, so it is taken to count.
        var unsent = polls.Count == 0
            ? MissingCounters.None
            : new(!polls.Exists(p => p.DayDistance), !polls.Exists(p => p.DayEnergy), !polls.Exists(p => p.SinceChargeEnergy));
        cache?.Set(key, unsent, unsent == MissingCounters.None ? CountsCacheTtl : UnsentCountersCacheTtl);
        return unsent;
    }

    private static string BatteryUseTodayCacheKey(int vehicleId) => $"battery-use-today/{vehicleId}";

    private sealed record BatteryUseToday(double? Percent);

    /// <summary>
    /// Points of the battery a BEV used since midnight, or null on a day a charge hid part of the
    /// driving.
    /// </summary>
    private async Task<double?> GetBatteryUseTodayAsync(int vehicleId, CancellationToken ct)
    {
        var key = BatteryUseTodayCacheKey(vehicleId);
        if (cache?.TryGetValue(key, out BatteryUseToday? known) == true && known is not null) return known.Percent;

        var percent = await ReadBatteryUseTodayAsync(vehicleId, ct);
        cache?.Set(key, new BatteryUseToday(percent), MergedLatestCacheTtl);
        return percent;
    }

    private async Task<double?> ReadBatteryUseTodayAsync(int vehicleId, CancellationToken ct)
    {
        var todayStart = TodayStart;
        var use = new BatteryUse();
        double? used = null;
        if (await LastSocBeforeAsync(vehicleId, todayStart, ct) is { } before)
        {
            use.Add(before.OdometerKm, before.EvSocPercent, before.IsCharging, before.LastChargeStateAt);
            used = 0;
        }

        var readings = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt >= todayStart &&
                        (s.EvSocPercent != null || s.OdometerKm != null || s.IsCharging != null))
            .OrderBy(s => s.RecordedAt)
            .Select(s => new { s.OdometerKm, s.EvSocPercent, s.IsCharging, s.LastChargeStateAt })
            .ToListAsync(ct);
        foreach (var reading in readings)
        {
            if (use.Add(reading.OdometerKm, reading.EvSocPercent, reading.IsCharging, reading.LastChargeStateAt) is not { } step) continue;
            if (step.Unseen) return null;
            used = (used ?? 0) + step.Percent;
        }

        return used;
    }

    private static string LastChargeCacheKey(int vehicleId) => $"last-charge/{vehicleId}";

    /// <summary>
    /// Where the car's last charge ended: the odometer, null when no charge is in the readings (a
    /// car's first charge after GarageStack began recording has not happened yet), and the state of
    /// charge a BEV left it with, null as well until a reading after it, and when the readings since
    /// have a charge in them that hides part of the driving (see <see cref="BatteryUse"/>).
    /// </summary>
    private sealed record LastCharge(double? OdometerKm, double? SocPercentAfter = null);

    /// <summary>
    /// The car's last charge. Remembered for <see cref="DistanceSinceCharge.CacheFor"/>, and so is
    /// that there was none: a car that was never plugged in would otherwise be searched for again on
    /// every read.
    /// </summary>
    private async Task<LastCharge> GetLastChargeAsync(int vehicleId, CancellationToken ct)
    {
        var key = LastChargeCacheKey(vehicleId);
        if (cache is not null && cache.TryGetValue(key, out LastCharge? known) && known is not null)
            return known;

        var charge = await ReadLastChargeAsync(vehicleId, ct);
        cache?.Set(key, charge, charge.OdometerKm is null ? DistanceSinceCharge.CacheNoChargeFor : DistanceSinceCharge.CacheFor);
        return charge;
    }

    private async Task<LastCharge> ReadLastChargeAsync(int vehicleId, CancellationToken ct)
    {
        // Only a car known to plug in. A plain hybrid never charges from a plug: what its battery does
        // at a standstill (an engine topping it up at a red light) is not a charge, and there is none
        // to count from. A car whose drivetrain is not known yet could be one, so it gets nothing either.
        if (await GetDrivetrainAsync(vehicleId, ct) is not { } drivetrain || !VehicleTypeHelper.CanCharge(drivetrain))
            return new(null);

        var now = UtcNow;

        // The nearest span that holds a sign of a charge. The signs are the newest readings that show
        // the car charging, compared by when each was true of the car rather than by when its row
        // landed (a gateway that starts again sends an old charge state in a new row), and the end
        // time the car reports, which only counts when the time itself is inside the span: a car
        // that reports a zero or an old epoch there has told us nothing about a charge.
        DateTime? endedAt = null;
        foreach (var window in DistanceSinceCharge.SearchWindows)
        {
            var since = now - window;
            var charging = await db.TelemetrySnapshots
                .AsNoTracking()
                .Where(s => s.VehicleId == vehicleId && s.RecordedAt >= since && s.IsCharging == true)
                .OrderByDescending(s => s.RecordedAt)
                .Take(DistanceSinceCharge.ChargingReadingsCompared)
                .Select(s => new { s.RecordedAt, s.LastChargeStateAt })
                .ToListAsync(ct);
            DateTime? lastSeenCharging = charging.Count == 0
                ? null
                : charging.Max(r => DistanceSinceCharge.ChargingReadingAt(r.RecordedAt, r.LastChargeStateAt));

            // A charge too short for a poll to catch still leaves the end time the car reports.
            var reportedEnd = await db.TelemetrySnapshots
                .AsNoTracking()
                .Where(s => s.VehicleId == vehicleId && s.RecordedAt >= since && s.ChargingLastEndAt >= since)
                .OrderByDescending(s => s.RecordedAt)
                .Select(s => s.ChargingLastEndAt)
                .FirstOrDefaultAsync(ct);

            endedAt = DistanceSinceCharge.LastChargeAt(now, reportedEnd, lastSeenCharging);
            if (endedAt is not null) break;
        }

        var odometerAtEnd = endedAt is { } end ? await GetOdometerAtAsync(vehicleId, end, ct) : null;

        // A charge the polls missed entirely: the gateway reads a parked car rarely, so a charge can
        // start and end between two reads. After the last charge there is evidence of (or, with none
        // known, within the lookback), a state of charge that climbed with the car standing still is
        // one, and it is the later charge if it came after. Never read further back than the lookback.
        var lookbackStart = now - DistanceSinceCharge.SocRiseLookback;
        var riseFrom = endedAt is { } knownEnd && knownEnd > lookbackStart ? knownEnd : lookbackStart;
        var rows = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId
                && s.RecordedAt >= riseFrom
                && (s.EvSocPercent != null || s.OdometerKm != null))
            .OrderBy(s => s.RecordedAt)
            .Select(s => new { s.RecordedAt, s.OdometerKm, s.EvSocPercent, s.IsCharging, s.LastChargeStateAt })
            .ToListAsync(ct);
        var readings = BatteryUse.WithoutReplays(rows, r => r.LastChargeStateAt).ToList();
        var rise = DistanceSinceCharge.LastSocRiseCharge(
            readings.Select(r => new DistanceSinceCharge.SocReading(r.RecordedAt, r.OdometerKm, r.EvSocPercent)));

        var (chargeAt, odometer) = rise is { } missed && (endedAt is not { } known || missed.At > known)
            ? (missed.At, missed.OdometerKm)
            : (endedAt, odometerAtEnd);

        // What a BEV used since is what it left the charge with less what it holds now, as long as every
        // step in between is known. A charge from before the readings above has none to start from.
        if (drivetrain != "bev" || chargeAt is not { } at || odometer is not { } km || at < lookbackStart)
            return new(odometer);

        var use = new BatteryUse();
        use.Add(km, null, null);
        double? socAfter = null;
        foreach (var reading in readings.Where(r => r.RecordedAt >= at))
        {
            var step = use.Add(reading.OdometerKm, reading.EvSocPercent, reading.IsCharging, reading.LastChargeStateAt);
            if (step is { Unseen: true }) return new(odometer);
            if (use.IsCharging)
                socAfter = null;
            else if (socAfter is null && reading.EvSocPercent is { } soc)
            {
                // First seen again down the road: what it took to get there nobody knows.
                if (use.OdometerKm - km > BatteryUse.UnseenKm) return new(odometer);
                socAfter = soc;
            }
        }

        return new(odometer, socAfter);
    }

    // A finished day's statistics cannot change: every row is stamped when it arrives, so no row
    // lands on a day that has ended. The margin covers the merge window, which folds messages
    // arriving just after midnight into a row stamped before it; compaction folds old rows but
    // keeps each day's figures. The expiry only bounds how long an idle period stays in memory.
    private static readonly TimeSpan DayFinishedMargin = TimeSpan.FromHours(1);
    private static readonly TimeSpan DailyStatCacheTtl = TimeSpan.FromDays(7);

    // With what is worked out for the car: that changes when the owner corrects its drivetrain, or
    // when it starts to send its counters.
    private static string DailyStatCacheKey(int vehicleId, MissingCounters missing, TimeZoneInfo zone, DateOnly date) =>
        $"daily-stat/{vehicleId}/{(missing.DayDistance ? "odometer" : "counter")}-{(missing.DayEnergy ? "battery" : "counter")}/{zone.Id}/{date:yyyy-MM-dd}";

    public async Task<IReadOnlyList<DailyStat>> GetDailyStatsAsync(
        int vehicleId, DateOnly from, DateOnly to, TimeZoneInfo zone, DateOnly today, CancellationToken ct = default)
    {
        var missing = await GetMissingCountersAsync(vehicleId, ct);
        if (cache is null) return await ReadDailyStatsAsync(vehicleId, missing, from, to, zone, today, ct);

        // Finished days come from the cache, and only the span from the first day it lacks to the
        // last is read: a statistics page opened again reads today (and, for an hour after
        // midnight, yesterday) rather than the whole period.
        var last = to < today ? to : today;
        var finishedBefore = UtcNow - DayFinishedMargin;
        bool IsFinished(DateOnly date) => ZoneTime.StartOfDay(date.AddDays(1), zone) <= finishedBefore;

        var byDate = new SortedDictionary<DateOnly, DailyStat>();
        DateOnly? firstMissing = null, lastMissing = null;
        for (var date = from; date <= last; date = date.AddDays(1))
        {
            if (IsFinished(date) && cache.TryGetValue(DailyStatCacheKey(vehicleId, missing, zone, date), out DailyStat? hit) && hit is not null)
            {
                byDate[date] = hit;
                continue;
            }
            firstMissing ??= date;
            lastMissing = date;
        }

        if (firstMissing is { } readFrom && lastMissing is { } readTo)
        {
            // A day the cache held inside the span is read again too; the fresh answer wins.
            foreach (var day in await ReadDailyStatsAsync(vehicleId, missing, readFrom, readTo, zone, today, ct))
            {
                if (IsFinished(day.Date))
                    cache.Set(DailyStatCacheKey(vehicleId, missing, zone, day.Date), day, DailyStatCacheTtl);
                byDate[day.Date] = day;
            }
        }

        return [.. byDate.Values];
    }

    private async Task<IReadOnlyList<DailyStat>> ReadDailyStatsAsync(
        int vehicleId, MissingCounters missing, DateOnly from, DateOnly to, TimeZoneInfo zone, DateOnly today, CancellationToken ct)
    {
        var builder = new DailyStatsBuilder(zone, from, to, today, missing.DayDistance, missing.DayEnergy);
        var (start, end) = DailyStatsBuilder.UtcRange(from, to < today ? to : today, zone);

        // The since-last-charge reading the first day's share of that counter starts from, the
        // odometer reading its distance is checked from, what the day counters held before it, the
        // outside temperature a parked car's 0 is checked against, and where its use is read off the
        // battery the state of charge that starts from. Always the last ones before that day,
        // whichever span is read, so a cached day and a day read inside a longer span come out the
        // same. Oldest first, as the builder reads them in arrival order.
        var before = await LastBeforeAsync(vehicleId, start, s => s.PowerUsageSinceLastCharge != null, ct);
        var odometerBefore = await LastBeforeAsync(vehicleId, start, s => s.OdometerKm != null, ct);
        var counterBefore = await LastBeforeAsync(vehicleId, start, s => s.PowerUsageOfDay != null, ct);
        var distanceBefore = await LastBeforeAsync(vehicleId, start, s => s.MileageOfTheDay != null, ct);
        var outsideBefore = await LastBeforeAsync(vehicleId, start, OutsideTemperature.StandsByItself, ct);
        var socBefore = missing.DayEnergy ? await LastSocBeforeAsync(vehicleId, start, ct) : null;
        foreach (var reading in new[] { before, odometerBefore, counterBefore, distanceBefore, outsideBefore, socBefore }
            .OfType<TelemetryHistoryPoint>().OrderBy(r => r.RecordedAt))
            builder.Add(reading);

        // Streamed in arrival order rather than loaded: a year is a few hundred thousand rows, each
        // folded into its day as it arrives. Only the chart fields are read (TelemetryHistoryPoint),
        // which the partial chart index covers.
        var readings = db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt >= start && s.RecordedAt < end)
            .Where(HasChartData)
            .OrderBy(s => s.RecordedAt)
            .Select(TelemetryHistoryPoint.Projection)
            .AsAsyncEnumerable();

        await foreach (var reading in readings.WithCancellation(ct))
            builder.Add(reading);

        return builder.Build();
    }

    // The last state of charge before a moment, with the odometer the car stood at.
    private async Task<TelemetryHistoryPoint?> LastSocBeforeAsync(int vehicleId, DateTime before, CancellationToken ct) =>
        await LastBeforeAsync(vehicleId, before, s => s.EvSocPercent != null, ct) is { } reading
            ? reading with { OdometerKm = reading.OdometerKm ?? await GetOdometerAtAsync(vehicleId, reading.RecordedAt, ct) }
            : null;

    private Task<TelemetryHistoryPoint?> LastBeforeAsync(
        int vehicleId, DateTime before, Expression<Func<TelemetrySnapshot, bool>> carrying, CancellationToken ct) =>
        db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt < before)
            .Where(carrying)
            .OrderByDescending(s => s.RecordedAt)
            .Select(TelemetryHistoryPoint.Projection)
            .FirstOrDefaultAsync(ct);

    public Task<PositionFix?> GetLatestPositionAsync(int vehicleId, CancellationToken ct = default) =>
        db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.Latitude != null && s.Longitude != null)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => new PositionFix(s.Latitude!.Value, s.Longitude!.Value, s.Heading))
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<TripPoint>> GetGpsFixesAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        // Includes speed=0 fixes: the trip splitter needs them to see the car parked between
        // back-to-back trips. Ordered newest-first with a cap, then reversed back to chronological
        // order below: if the cap is ever hit, it's the oldest rows in the range that get dropped,
        // not the newest - recent trips matter more to users than the tail of a 90-day window.
        var fixes = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt >= from && s.RecordedAt < to
                        && s.Latitude != null && s.Longitude != null)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => new TripPoint(s.RecordedAt, s.Latitude!.Value, s.Longitude!.Value, s.Speed, null))
            .Take(MaxRawRowsPerQuery)
            .ToListAsync(ct);

        if (fixes.Count == MaxRawRowsPerQuery)
            logger?.LogWarning(
                "GetGpsFixesAsync hit the {Cap}-row cap for vehicleId={VehicleId} ({From} to {To}); oldest rows in range were dropped",
                MaxRawRowsPerQuery, vehicleId, from, to);

        fixes.Reverse();
        return fixes;
    }

    public Task<DateTime?> GetFirstGpsFixAtAsync(int vehicleId, CancellationToken ct = default) =>
        db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.Latitude != null && s.Longitude != null)
            .OrderBy(s => s.RecordedAt)
            .Select(s => (DateTime?)s.RecordedAt)
            .FirstOrDefaultAsync(ct);

    public Task<TripPoint?> GetLastGpsFixBeforeAsync(int vehicleId, DateTime before, CancellationToken ct = default) =>
        db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt < before && s.Latitude != null && s.Longitude != null)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => new TripPoint(s.RecordedAt, s.Latitude!.Value, s.Longitude!.Value, s.Speed, null))
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<DateTime>> GetReportTimesAsync(
        int vehicleId, DateTime after, DateTime before, int limit, CancellationToken ct = default) =>
        await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt > after && s.RecordedAt < before)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => s.RecordedAt)
            .Take(limit)
            .ToListAsync(ct);

    // Newest first rather than a MAX: this walks the (VehicleId, RecordedAt) index backwards and
    // stops at the first row carrying a reading, where MAX would read every row before `at`.
    public Task<double?> GetOdometerAtAsync(int vehicleId, DateTime at, CancellationToken ct = default) =>
        db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt <= at && s.OdometerKm != null)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => s.OdometerKm)
            .FirstOrDefaultAsync(ct);

    public Task<OdometerReading?> GetFirstOdometerSinceAsync(int vehicleId, DateTime since, CancellationToken ct = default) =>
        db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt >= since && s.OdometerKm != null)
            .OrderBy(s => s.RecordedAt)
            .Select(s => new OdometerReading(s.RecordedAt, s.OdometerKm!.Value))
            .FirstOrDefaultAsync(ct);

    // How far before the newest level a poll's other battery rows may lie and still be merged
    // with it. See GetBatteryLevelAtAsync.
    private static readonly TimeSpan BatteryLevelSpread = TimeSpan.FromMinutes(30);

    // A poll's battery readings arrive in separate rows (vehicle status, charge status), so the
    // level is merged from the newest of each. Only from rows close to the newest level, though: a
    // field the car stopped sending would otherwise come from hours or a charge earlier, and a
    // trip's start and end would each mix two moments. The capacity hardly changes, so it may come
    // from any earlier row.
    public async Task<BatteryLevel?> GetBatteryLevelAtAsync(int vehicleId, DateTime at, CancellationToken ct = default)
    {
        var before = db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt <= at);

        var newestLevelAt = await before
            .Where(s => s.EvSocPercent != null || s.HvSocKwh != null)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => (DateTime?)s.RecordedAt)
            .FirstOrDefaultAsync(ct);

        double? socPercent = null;
        double? kwh = null;
        double? capacityKwh = null;
        if (newestLevelAt is { } newest)
        {
            var readings = await before
                .Where(s => s.RecordedAt >= newest - BatteryLevelSpread &&
                            (s.EvSocPercent != null || s.HvSocKwh != null || s.HvTotalCapacityKwh != null))
                .OrderByDescending(s => s.RecordedAt)
                .Select(s => new BatteryLevel(s.EvSocPercent, s.HvSocKwh, s.HvTotalCapacityKwh))
                .ToListAsync(ct);
            foreach (var reading in readings)
            {
                socPercent ??= reading.SocPercent;
                kwh ??= reading.HvSocKwh;
                capacityKwh ??= reading.HvTotalCapacityKwh;
            }
        }

        capacityKwh ??= await before
            .Where(s => s.HvTotalCapacityKwh != null)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => s.HvTotalCapacityKwh)
            .FirstOrDefaultAsync(ct);

        return socPercent is null && kwh is null && capacityKwh is null
            ? null
            : new BatteryLevel(socPercent, kwh, capacityKwh);
    }

    public Task<double?> GetBatteryVoltageAtAsync(int vehicleId, DateTime at, CancellationToken ct = default) =>
        db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt <= at && s.BatteryVoltage != null)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => s.BatteryVoltage)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<double>> GetDayCounterReadingsAsync(
        int vehicleId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var before = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt <= from && s.PowerUsageOfDay != null)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => s.PowerUsageOfDay)
            .FirstOrDefaultAsync(ct);
        var during = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt > from && s.RecordedAt <= to && s.PowerUsageOfDay != null)
            .OrderBy(s => s.RecordedAt)
            .Select(s => s.PowerUsageOfDay!.Value)
            .ToListAsync(ct);

        return before is { } first ? [first, .. during] : during;
    }

    public async Task<IReadOnlyList<ElevationReading>> GetElevationsAsync(
        int vehicleId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var rows = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt >= from && s.RecordedAt <= to
                        && s.Elevation >= ElevationReading.LowestRoadM && s.Elevation <= ElevationReading.HighestRoadM)
            .OrderBy(s => s.RecordedAt)
            .Select(s => new ElevationReading(s.RecordedAt, s.Elevation!.Value))
            // A bound on what is read for a trip that ran on for days on a stuck sensor.
            .Take(ElevationReading.MaxReadings * 4)
            .ToListAsync(ct);
        return Stride(rows, ElevationReading.MaxReadings);
    }

    public async Task<IReadOnlyList<TemperaturePoint>> GetTemperaturesAsync(
        int vehicleId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var start = TemperatureCurve.StepStart(from);
        // What a parked car's 0 at the start of the period is checked against.
        var before = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt < start)
            .Where(OutsideTemperature.StandsByItself)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => new TemperatureReading(s.RecordedAt, s.InteriorTemperature, s.ExteriorTemperature, s.EngineRunning))
            .FirstOrDefaultAsync(ct);
        var readings = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt >= start && s.RecordedAt < to
                        && (s.InteriorTemperature != null || s.ExteriorTemperature != null))
            .OrderBy(s => s.RecordedAt)
            .Select(s => new TemperatureReading(s.RecordedAt, s.InteriorTemperature, s.ExteriorTemperature, s.EngineRunning))
            .ToListAsync(ct);
        return TemperatureCurve.Build(before is null ? readings : readings.Prepend(before), from, to);
    }

    // Every n-th reading so at most `max` are left, the last one kept: a profile needs its shape,
    // not every fix, and an hour-long trip already fits.
    private static List<ElevationReading> Stride(List<ElevationReading> readings, int max)
    {
        if (readings.Count <= max) return readings;
        var step = (readings.Count + max - 1) / max;
        var kept = readings.Where((_, i) => i % step == 0).ToList();
        if (kept[^1] != readings[^1]) kept.Add(readings[^1]);
        return kept;
    }

    // See DayDistance. Readings that start inside the window (a fresh install) start from the
    // first odometer reading there is. One query for a car whose counter is sane.
    private async Task<double?> CheckDayDistanceAsync(
        int vehicleId, double counterKm, double odometerKm, DateTime todayStart, CancellationToken ct)
    {
        var windowStart = await GetOdometerAtAsync(vehicleId, UtcNow - DayDistance.Window, ct)
            ?? await GetFirstOdometerAsync(vehicleId, ct);
        if (windowStart is not { } start || !DayDistance.IsBeyondOdometer(counterKm, odometerKm, start))
            return counterKm;

        var distance = await GetDistanceSinceAsync(vehicleId, odometerKm, todayStart, ct);
        logger?.LogDebug(
            "Day distance counter {CounterKm} km exceeds the odometer's gain since {WindowStartKm} km; using {DistanceKm} km for vehicleId={VehicleId}",
            counterKm, start, distance, vehicleId);
        return distance;
    }

    private async Task<double?> GetDistanceSinceAsync(int vehicleId, double odometerKm, DateTime since, CancellationToken ct) =>
        DayDistance.FromOdometer(
            odometerKm, await GetOdometerAtAsync(vehicleId, since, ct) ?? await GetFirstOdometerAsync(vehicleId, ct));

    private Task<double?> GetFirstOdometerAsync(int vehicleId, CancellationToken ct) =>
        db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.OdometerKm != null)
            .OrderBy(s => s.RecordedAt)
            .Select(s => s.OdometerKm)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<StatusReading>> GetStatusReadingsAsync(int vehicleId, int count, CancellationToken ct = default)
    {
        var rows = await db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.IsLocked != null)
            .OrderByDescending(s => s.RecordedAt)
            .Take(count * RowsPerPoll)
            .ToListAsync(ct);

        return [.. NewestPolls(rows, r => r.RecordedAt, r => r.LastVehicleStateAt, count)
            .Select(r => new StatusReading(r.RecordedAt, r))];
    }

    // Twice the rows for the polls asked for: a delivered-again poll takes a row of its own, which
    // NewestPolls folds away.
    private const int RowsPerPoll = 2;

    // The gateway stamps every poll (LastVehicleStateAt), and a poll delivered again carries the
    // stamp of the one it repeats, so the stamp tells an old poll in a new row from a new poll.
    private static IEnumerable<T> NewestPolls<T>(
        IEnumerable<T> rows, Func<T, DateTime> recordedAt, Func<T, DateTime?> polledAt, int count) =>
        rows
            .GroupBy(r => polledAt(r) ?? recordedAt(r))
            .Select(poll => poll.MinBy(recordedAt)!)
            .OrderByDescending(recordedAt)
            .Take(count);

    // A charge poll always says whether the car is charging, and its stop reason, if any, arrives
    // within the same few seconds, so it lands on the same row.
    public Task<ChargingReport?> GetNewestChargingReportAsync(int vehicleId, CancellationToken ct = default) =>
        db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.IsCharging != null)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => new ChargingReport(s.RecordedAt, s.LastVehicleStateAt, s.ChargingStopReason))
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<ChargeSession>> GetChargeSessionsAsync(
        int vehicleId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        // A margin either side, so a session that crosses an edge of the period is seen whole.
        var readFrom = from - ChargeSessionHistory.SessionLookaround;
        var readTo = to + ChargeSessionHistory.SessionLookaround;
        var readings = await ReadChargeReadingsAsync(vehicleId, readFrom, readTo, ct);
        return ChargeSessionHistory.Build(readings, from, to);
    }

    public async Task<IReadOnlyList<ChargeSessionPowerPoint>> GetChargePowerAsync(
        int vehicleId, DateTime from, DateTime to, CancellationToken ct = default) =>
        ChargeSessionHistory.PowerCurve(await ReadChargeReadingsAsync(vehicleId, from, to, ct));

    private async Task<List<ChargeSessionReading>> ReadChargeReadingsAsync(
        int vehicleId, DateTime from, DateTime to, CancellationToken ct)
    {
        var query = db.TelemetrySnapshots
            .AsNoTracking()
            .Where(s => s.VehicleId == vehicleId &&
                s.RecordedAt >= from && s.RecordedAt <= to &&
                (s.IsCharging != null ||
                 s.EvSocPercent != null ||
                 s.ChargingType != null ||
                 s.ChargingLastStartAt != null ||
                 s.ChargingLastEndAt != null ||
                 s.OdometerKm != null ||
                 s.Latitude != null ||
                 s.Longitude != null ||
                 s.HvSocKwh != null ||
                 s.HvPower != null ||
                 s.ObcPowerSinglePhase != null ||
                 s.ObcPowerThreePhase != null))
            .OrderBy(s => s.RecordedAt).ThenBy(s => s.Id)
            .Select(ChargeSessionReading.Projection)
            .AsAsyncEnumerable()
            .WithCancellation(ct);

        var readings = new List<ChargeSessionReading>();
        await foreach (var reading in query)
            readings.Add(reading);
        return readings;
    }

    // Ordered on the group before projecting: EF cannot translate an OrderBy on a property of a
    // record built through its constructor, so sorting after the Select fails at runtime.
    // An iterator rather than the query itself, so the token reaches the query: returned as is, a
    // caller's token never did, and an export kept reading every row after the browser had gone.
    public async IAsyncEnumerable<TelemetrySnapshot> StreamAllAsync(
        int vehicleId, DateTime? since = null, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var query = db.TelemetrySnapshots.AsNoTracking().Where(s => s.VehicleId == vehicleId);
        if (since is { } from)
            query = query.Where(s => s.RecordedAt >= from);
        var rows = query
            .OrderBy(s => s.RecordedAt).ThenBy(s => s.Id)
            .AsAsyncEnumerable()
            .WithCancellation(ct);
        await foreach (var row in rows)
            yield return row;
    }

    public async Task<VehicleAggregateStats> GetAggregateStatsAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        // Single grouped query instead of two round-trips: total count and the
        // ClimateOn == true count are both conditional aggregates over the same filtered set.
        // Grouping by a constant gives one row, or none for an empty period: Single says so, where
        // First made EF warn about taking the first of an unordered result.
        var agg = await db.TelemetrySnapshots
            .Where(s => s.VehicleId == vehicleId && s.RecordedAt >= from && s.RecordedAt <= to && s.ClimateOn != null)
            .GroupBy(s => 1)
            .Select(g => new { Known = g.Count(), On = g.Count(s => s.ClimateOn == true) })
            .SingleOrDefaultAsync(ct);

        var climateKnown = agg?.Known ?? 0;
        var climateOn = agg?.On ?? 0;

        return new VehicleAggregateStats(
            ClimateUsagePct: climateKnown > 0 ? (int)Math.Round((double)climateOn / climateKnown * 100) : null,
            ClimateOnSnapshots: climateOn,
            TotalClimateSnapshots: climateKnown
        );
    }
}
