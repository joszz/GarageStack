using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>
/// Stores and queries raw and merged vehicle telemetry. Each MQTT message from the SAIC
/// gateway carries only the field(s) for one topic, so a single "poll" of the vehicle
/// arrives as several narrow rows within a short window - <see cref="AddAsync"/> and
/// <see cref="MergeIntoAsync"/> exist so a caller (MqttConsumerService) can fold those rows
/// into one, while the Get* methods present a merged view back out for the API/dashboard.
/// </summary>
public interface ITelemetryRepository
{
    /// <summary>Inserts <paramref name="snapshot"/> as a new row and returns its generated id.</summary>
    Task<long> AddAsync(TelemetrySnapshot snapshot, CancellationToken ct = default);

    /// <summary>
    /// Overwrites every field on the row identified by <paramref name="rowId"/> with the
    /// corresponding non-null field from <paramref name="patch"/> (last-write-wins per field).
    /// Used to fold a follow-up MQTT message into the same row an earlier message in the same
    /// poll cycle already created.
    /// </summary>
    Task MergeIntoAsync(long rowId, TelemetrySnapshot patch, CancellationToken ct = default);

    /// <summary>
    /// Builds a single "current state" snapshot by merging the most recent rows for
    /// <paramref name="vehicleId"/> field-by-field (first non-null value per field wins,
    /// newest row first), since no single MQTT message carries every field at once. Only what
    /// the readings say: <see cref="GetCurrentStateAsync"/> is what a screen shows.
    /// </summary>
    Task<TelemetrySnapshot?> GetMergedLatestAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>
    /// The merged state as the dashboard, the widget endpoint and the SignalR live updates show
    /// it: <see cref="GetMergedLatestAsync"/>, with what the car does not count itself worked out:
    /// today's distance and the distance since a plug-in car's last charge from the odometer, and
    /// the energy a BEV used over the same two from its state of charge (the <c>...Calculated</c>
    /// flags of <see cref="TelemetrySnapshot"/> say which), and without an outside temperature the car
    /// did not measure (<see cref="TelemetrySnapshot.ExteriorTemperatureUnmeasured"/>), and with the voltage the 12V
    /// battery has held (<see cref="TelemetrySnapshot.BatteryVoltageSustained"/>). Nothing else
    /// needs those, so the Worker reads the merged state and never pays for the lookups.
    /// </summary>
    Task<TelemetrySnapshot?> GetCurrentStateAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>The newest GPS fix of <paramref name="vehicleId"/>, however long ago; null when it never sent one.</summary>
    Task<PositionFix?> GetLatestPositionAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>
    /// One <see cref="DailyStat"/> per local day in <paramref name="zone"/>, from
    /// <paramref name="from"/> to <paramref name="to"/> (or <paramref name="today"/>, whichever comes
    /// first), worked out from every reading of those days.
    /// </summary>
    Task<IReadOnlyList<DailyStat>> GetDailyStatsAsync(
        int vehicleId, DateOnly from, DateOnly to, TimeZoneInfo zone, DateOnly today, CancellationToken ct = default);

    /// <summary>
    /// The GPS fixes recorded from <paramref name="from"/> up to (not including) <paramref name="to"/>,
    /// oldest first: every row carrying a position, with the speed when that row has one. The raw
    /// material <see cref="Helpers.TripSegmenter"/> cuts trips from.
    /// </summary>
    Task<IReadOnlyList<TripPoint>> GetGpsFixesAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default);

    /// <summary>When the vehicle's first GPS fix was recorded, or null when it has never reported a position.</summary>
    Task<DateTime?> GetFirstGpsFixAtAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>
    /// The newest GPS fix recorded before <paramref name="before"/>, or null when there is none:
    /// where the car stood when the fixes read from <paramref name="before"/> onwards begin.
    /// </summary>
    Task<TripPoint?> GetLastGpsFixBeforeAsync(int vehicleId, DateTime before, CancellationToken ct = default);

    /// <summary>
    /// When each report of any kind arrived after <paramref name="after"/> and before
    /// <paramref name="before"/>, newest first and at most <paramref name="limit"/> of them: enough
    /// to tell when a parked car woke up.
    /// </summary>
    Task<IReadOnlyList<DateTime>> GetReportTimesAsync(
        int vehicleId, DateTime after, DateTime before, int limit, CancellationToken ct = default);

    /// <summary>
    /// The odometer as last reported at or before <paramref name="at"/>, or null when the vehicle
    /// had not reported one by then. The odometer only counts up, so the latest reading is the
    /// reading at that moment.
    /// </summary>
    Task<double?> GetOdometerAtAsync(int vehicleId, DateTime at, CancellationToken ct = default);

    /// <summary>
    /// The first odometer reading at or after <paramref name="since"/>, or null when there is none:
    /// what the car's driving pace is counted from. See <see cref="Helpers.DrivingPace"/>.
    /// </summary>
    Task<Helpers.OdometerReading?> GetFirstOdometerSinceAsync(int vehicleId, DateTime since, CancellationToken ct = default);

    /// <summary>
    /// The last battery level reported at or before <paramref name="at"/>: the newest charge level
    /// and kWh from the rows of about one poll, and the newest capacity from any time before.
    /// </summary>
    Task<BatteryLevel?> GetBatteryLevelAtAsync(int vehicleId, DateTime at, CancellationToken ct = default);

    /// <summary>
    /// The 12V battery voltage as last reported at or before <paramref name="at"/>, or null when
    /// the vehicle had not reported one by then.
    /// </summary>
    Task<double?> GetBatteryVoltageAtAsync(int vehicleId, DateTime at, CancellationToken ct = default);

    /// <summary>
    /// The day counter's (powerUsageOfDay) readings over a trip, oldest first: the last one at or
    /// before <paramref name="from"/>, then every one after it up to <paramref name="to"/>. Empty
    /// when the car reports no such counter. See <see cref="Helpers.TripCounterUse"/>.
    /// </summary>
    Task<IReadOnlyList<double>> GetDayCounterReadingsAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default);

    /// <summary>
    /// The height the car's GPS reported from <paramref name="from"/> to <paramref name="to"/>,
    /// oldest first, leaving out readings no road could be at (see <see cref="ElevationReading.IsPlausible"/>).
    /// </summary>
    Task<IReadOnlyList<ElevationReading>> GetElevationsAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default);

    /// <summary>
    /// The temperature in and outside the car from <paramref name="from"/> up to (not including)
    /// <paramref name="to"/>, in even steps, oldest first. See <see cref="Helpers.TemperatureCurve"/>.
    /// </summary>
    Task<IReadOnlyList<TemperaturePoint>> GetTemperaturesAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default);

    /// <summary>
    /// The car's last <paramref name="count"/> status polls (lock, doors, windows), newest first.
    /// A poll the broker delivers again, as it does with retained messages on a reconnect, is still
    /// one poll: it comes back once, at the time it first arrived.
    /// </summary>
    Task<IReadOnlyList<StatusReading>> GetStatusReadingsAsync(int vehicleId, int count, CancellationToken ct = default);

    /// <summary>
    /// The newest reading that says whether the car is charging, or null when there is none. The
    /// stop reason is read from that one reading: the gateway sends a reason only while the car
    /// reports one, so the newest reason on record can belong to a charge that ended long ago.
    /// </summary>
    Task<ChargingReport?> GetNewestChargingReportAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>
    /// Charge sessions rebuilt from the vehicle's charging-state transitions that overlap
    /// [<paramref name="from"/>, <paramref name="to"/>), newest first, without their power curves.
    /// </summary>
    Task<IReadOnlyList<ChargeSession>> GetChargeSessionsAsync(
        int vehicleId, DateTime from, DateTime to, CancellationToken ct = default);

    /// <summary>The charging power recorded between <paramref name="from"/> and <paramref name="to"/>: one session's curve.</summary>
    Task<IReadOnlyList<ChargeSessionPowerPoint>> GetChargePowerAsync(
        int vehicleId, DateTime from, DateTime to, CancellationToken ct = default);

    /// <summary>
    /// Every row recorded for <paramref name="vehicleId"/>, oldest first, one at a time: for the data
    /// export, which can run to hundreds of thousands of rows. With <paramref name="since"/>, only the
    /// rows recorded from then on, for the diagnostics download.
    /// </summary>
    IAsyncEnumerable<TelemetrySnapshot> StreamAllAsync(int vehicleId, DateTime? since = null, CancellationToken ct = default);

    /// <summary>Computes summary statistics (e.g. climate usage) over snapshots in the given date range.</summary>
    Task<VehicleAggregateStats> GetAggregateStatsAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default);
}
