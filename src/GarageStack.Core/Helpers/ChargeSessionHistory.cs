using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Rebuilds charge sessions from telemetry: a session runs from the reading where
/// drivetrain/charging turns true to the one where it turns false, and uses the gateway's own
/// charging/lastStart and charging/lastEnd times when they fall between those readings. A stretch
/// the battery gained nothing in is left out (<see cref="GainedNothing"/>). A charge no reading
/// caught, as on a car that charges on a timer while it sleeps, is rebuilt from those times
/// alone (<see cref="AddMissedSessions"/>).
/// <para>
/// A stop the gateway only assumes, because charge data stopped arriving
/// (<see cref="ChargingReport.IsAssumedStop"/>), does not end a session by itself: the next charge
/// data tells whether the charge went on or when it ended. It is the end after all when no charge
/// data follows, or when the car has since been driven or started another charge.
/// </para>
/// </summary>
public static class ChargeSessionHistory
{
    /// <summary>
    /// How far before and after a period the readings are taken, so a session that started before
    /// it or ends after it is still seen whole. A full charge from empty on a 2.3 kW socket takes
    /// about a day and a half.
    /// </summary>
    public static readonly TimeSpan SessionLookaround = TimeSpan.FromDays(2);

    /// <summary>The longest stretch the power curve is read for: a session plus its margins.</summary>
    public static readonly TimeSpan LongestPowerSpan = TimeSpan.FromDays(3);

    // The Worker folds the messages of one poll into a row over 15 seconds, so a poll that straddles
    // two rows can leave its charge stamp in the second.
    private static readonly TimeSpan SamePoll = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Whether a drivetrain has charge sessions. A plain hybrid never charges from a plug; a car
    /// whose type is not known yet gets them, as the browser shows the page for it too.
    /// </summary>
    public static bool Applies(string vehicleType) => vehicleType != "hev";

    /// <summary>
    /// The sessions in the readings that overlap [<paramref name="from"/>, <paramref name="to"/>),
    /// newest first.
    /// </summary>
    public static IReadOnlyList<ChargeSession> Build(
        IEnumerable<ChargeSessionReading> readings, DateTime from, DateTime to) =>
        Build(readings)
            .Where(s => s.StartedAt < to && (s.EndedAt is not { } end || end >= from))
            .ToArray();

    /// <summary>Every session in the readings, newest first.</summary>
    public static IReadOnlyList<ChargeSession> Build(IEnumerable<ChargeSessionReading> readings)
    {
        var sessions = new List<ChargeSession>();
        bool? charging = null;
        double? soc = null;
        double? batteryKwh = null;
        double? odometerKm = null;
        double? latitude = null;
        double? longitude = null;
        string? chargingType = null;
        DateTime? lastReportedStartAt = null;
        DateTime? lastReportedEndAt = null;
        DateTime? lastTransitionAt = null;
        DateTime? lastRecordedAt = null;
        DateTime? startedAt = null;
        double? startSoc = null;
        double? endSoc = null;
        double? startBatteryKwh = null;
        double? endBatteryKwh = null;
        double? sessionOdometerKm = null;
        double? sessionLatitude = null;
        double? sessionLongitude = null;
        string? sessionType = null;
        double? maxPowerKw = null;
        DateTime? newestChargeStateAt = null;
        DateTime? assumedStopAt = null;
        double? assumedStopOdometerKm = null;

        // Ends the running session, with the levels last seen while it ran.
        void EndSession(DateTime sessionStart, DateTime endedAt)
        {
            var session = CreateSession(
                sessionStart, endedAt, startSoc, endSoc, sessionType,
                startBatteryKwh, endBatteryKwh, sessionOdometerKm,
                sessionLatitude, sessionLongitude, maxPowerKw);
            if (!GainedNothing(session))
                sessions.Add(session);
            startedAt = null;
        }

        var ordered = WithoutReplays(readings);
        for (var i = 0; i < ordered.Count; i++)
        {
            var reading = ordered[i];
            // What the car held at the reading before this one, for a charge that started between them.
            var socBefore = soc;
            var batteryKwhBefore = batteryKwh;
            var previousAt = lastRecordedAt;
            lastRecordedAt = reading.RecordedAt;

            soc = reading.EvSocPercent ?? soc;
            batteryKwh = reading.HvSocKwh ?? batteryKwh;
            odometerKm = reading.OdometerKm ?? odometerKm;
            latitude = reading.Latitude ?? latitude;
            longitude = reading.Longitude ?? longitude;
            chargingType = reading.ChargingType ?? chargingType;
            lastReportedStartAt = reading.ChargingLastStartAt ?? lastReportedStartAt;
            lastReportedEndAt = reading.ChargingLastEndAt ?? lastReportedEndAt;
            newestChargeStateAt = reading.LastChargeStateAt ?? newestChargeStateAt;

            // Since an assumed stop the car was driven, or started another charge: what it reports
            // from here on is no longer about this session.
            var startedAnother = assumedStopAt is { } stop && lastReportedStartAt > stop;
            var sessionIsPast = startedAnother || (assumedStopAt is not null && odometerKm > assumedStopOdometerKm);

            if (charging == true && startedAt is not null && !sessionIsPast)
            {
                endSoc = soc;
                endBatteryKwh = batteryKwh;
                sessionOdometerKm = odometerKm;
                if (sessionLatitude is null || sessionLongitude is null)
                {
                    sessionLatitude = latitude;
                    sessionLongitude = longitude;
                }
                sessionType ??= ChargingKind.FromGateway(chargingType);
                maxPowerKw = Max(maxPowerKw, reading.PowerKw);
            }

            if (reading.IsCharging is not { } isCharging)
                continue;

            if (!isCharging && IsAssumedStop(reading, i + 1 < ordered.Count ? ordered[i + 1] : null, newestChargeStateAt))
            {
                if (charging == true && assumedStopAt is null)
                {
                    assumedStopAt = reading.RecordedAt;
                    assumedStopOdometerKm = odometerKm;
                }
                continue;
            }

            if (sessionIsPast && assumedStopAt is { } assumedStop && startedAt is { } pastStart)
            {
                var endedAt = !startedAnother && lastReportedEndAt is { } end && end >= pastStart && end <= reading.RecordedAt
                    ? end
                    : assumedStop;
                EndSession(pastStart, endedAt);
                charging = false;
                lastTransitionAt = endedAt;
            }
            assumedStopAt = null;
            assumedStopOdometerKm = null;

            if (isCharging && charging != true)
            {
                var reportedStart = lastReportedStartAt;
                var previousTransition = lastTransitionAt;
                startedAt = reportedStart is { } start &&
                    start <= reading.RecordedAt &&
                    (previousTransition is null || start >= previousTransition.Value)
                    ? start
                    : reading.RecordedAt;
                // A charge first seen part way through (it began while the car slept, as on a timer)
                // started at the level the reading before its reported start held, not at the
                // level it had climbed to by the first charging reading.
                var startedUnseen = startedAt < reading.RecordedAt && previousAt <= startedAt;
                startSoc = startedUnseen ? socBefore ?? soc : soc;
                endSoc = soc;
                startBatteryKwh = startedUnseen ? batteryKwhBefore ?? batteryKwh : batteryKwh;
                endBatteryKwh = batteryKwh;
                sessionOdometerKm = odometerKm;
                sessionLatitude = latitude;
                sessionLongitude = longitude;
                sessionType = ChargingKind.FromGateway(chargingType);
                maxPowerKw = reading.PowerKw;
            }
            else if (!isCharging && charging == true && startedAt is { } sessionStart)
            {
                var reportedEnd = lastReportedEndAt;
                var endedAt = reportedEnd is { } end &&
                    end >= sessionStart &&
                    end <= reading.RecordedAt
                    ? end
                    : reading.RecordedAt;

                endSoc = soc;
                endBatteryKwh = batteryKwh;
                sessionOdometerKm = odometerKm;
                EndSession(sessionStart, endedAt);
            }
            if (charging != isCharging)
                lastTransitionAt = reading.RecordedAt;
            charging = isCharging;
        }

        if (startedAt is { } unconfirmedStart && assumedStopAt is { } lastWord)
            EndSession(unconfirmedStart, lastWord);
        else if (startedAt is { } ongoingStart)
            sessions.Add(CreateSession(
                ongoingStart, null, startSoc, endSoc, sessionType,
                startBatteryKwh, endBatteryKwh, sessionOdometerKm,
                sessionLatitude, sessionLongitude, maxPowerKw));

        AddMissedSessions(ordered, sessions);
        return sessions.OrderByDescending(s => s.StartedAt).ToArray();
    }

    private static bool IsAssumedStop(ChargeSessionReading reading, ChargeSessionReading? next, DateTime? newestChargeStateAt)
    {
        var stamp = next?.LastChargeStateAt is { } nextStamp && next.RecordedAt - reading.RecordedAt <= SamePoll
            ? nextStamp
            : newestChargeStateAt;
        return new ChargingReport(reading.RecordedAt, reading.LastVehicleStateAt, null).IsAssumedStop(stamp);
    }

    // The gateway publishes its retained topics again when it starts, and the broker when the
    // Worker reconnects. Such a row carries the stamp of the poll it came from, older than one
    // already seen, and would otherwise reopen a charge that has ended, or report one again.
    private static List<ChargeSessionReading> WithoutReplays(IEnumerable<ChargeSessionReading> readings)
    {
        var ordered = new List<ChargeSessionReading>();
        DateTime? newestChargeStateAt = null;
        foreach (var reading in readings.OrderBy(r => r.RecordedAt).ThenBy(r => r.Id))
        {
            if (reading.LastChargeStateAt is { } stamp)
            {
                if (newestChargeStateAt is { } newest && stamp < newest)
                    continue;
                newestChargeStateAt = stamp;
            }
            ordered.Add(reading);
        }
        return ordered;
    }

    /// <summary>
    /// Adds the charges no reading caught charging (#685, #570). A car that charges on a timer while
    /// it sleeps sends nothing until it wakes: an HS charged from 17.6 to 99.6 % one night with no
    /// reading in between. Its own charging/lastStart and lastEnd still say when the charge ran.
    /// Such a pair counts as a charge when it is complete and at most <see cref="SessionLookaround"/>
    /// long, no session seen in the readings overlaps it, readings within that span either side of
    /// it show where the battery stood, and the battery holds more after it than before. Its power
    /// is not known, and its type only where the reading after it still names one. After part 1
    /// of GBernard314's #686.
    /// </summary>
    private static void AddMissedSessions(IReadOnlyList<ChargeSessionReading> readings, List<ChargeSession> sessions)
    {
        var reported = readings
            .Where(r => r is { ChargingLastStartAt: { } start, ChargingLastEndAt: { } end } &&
                        start < end && end - start <= SessionLookaround && r.RecordedAt >= end)
            .Select(r => (Start: r.ChargingLastStartAt!.Value, End: r.ChargingLastEndAt!.Value))
            .Distinct()
            .ToList();

        foreach (var (start, end) in reported)
        {
            if (sessions.Any(s => s.StartedAt < end && (s.EndedAt ?? DateTime.MaxValue) > start))
                continue;

            var before = readings.LastOrDefault(r => r.RecordedAt <= start && HoldsBatteryLevel(r));
            var after = readings.FirstOrDefault(r => r.RecordedAt >= end && HoldsBatteryLevel(r));
            if (before is null || after is null ||
                start - before.RecordedAt > SessionLookaround || after.RecordedAt - end > SessionLookaround)
                continue;

            var parkedAt = readings.LastOrDefault(r => r.RecordedAt <= start && r.Latitude is not null && r.Longitude is not null);
            var session = CreateSession(
                start, end, before.EvSocPercent, after.EvSocPercent, ChargingKind.FromGateway(after.ChargingType),
                before.HvSocKwh, after.HvSocKwh,
                readings.LastOrDefault(r => r.RecordedAt <= start && r.OdometerKm is not null)?.OdometerKm,
                parkedAt?.Latitude, parkedAt?.Longitude, null, isUnseen: true);
            if (session.EndSocPercent > session.StartSocPercent || session.BatteryEnergyGainedKwh > 0)
                sessions.Add(session);
        }
    }

    private static bool HoldsBatteryLevel(ChargeSessionReading r) => r.EvSocPercent is not null || r.HvSocKwh is not null;

    /// <summary>The charging power over time, from the readings of one session.</summary>
    public static IReadOnlyList<ChargeSessionPowerPoint> PowerCurve(IEnumerable<ChargeSessionReading> readings) =>
        readings
            .OrderBy(r => r.RecordedAt).ThenBy(r => r.Id)
            .Select(r => r.PowerKw is { } kw ? new ChargeSessionPowerPoint(r.RecordedAt, kw) : null)
            .OfType<ChargeSessionPowerPoint>()
            .ToArray();

    /// <summary>
    /// A finished stretch of "charging" that left the battery no fuller: the state of charge did
    /// not rise, nor did the energy in the battery where the car reports it. A car on the plug that
    /// runs its climate says it is charging while it takes mains power for the cabin, and ends a
    /// little lower than it started (a Marvel R did so every winter morning, discussion 527). A
    /// session still running is kept: it has had no time to gain anything.
    /// </summary>
    internal static bool GainedNothing(ChargeSession session) =>
        session.EndedAt is not null &&
        session.StartSocPercent is { } start && session.EndSocPercent is { } end && end <= start &&
        session.BatteryEnergyGainedKwh is not > 0;

    private static ChargeSession CreateSession(
        DateTime startedAt,
        DateTime? endedAt,
        double? startSoc,
        double? endSoc,
        string? chargingType,
        double? startBatteryKwh,
        double? endBatteryKwh,
        double? odometerKm,
        double? latitude,
        double? longitude,
        double? maxPowerKw,
        bool isUnseen = false)
    {
        double? batteryEnergyGainedKwh = startBatteryKwh is { } start && endBatteryKwh is { } end
            ? end - start
            : null;
        return new ChargeSession(
            startedAt, endedAt, startSoc, endSoc, chargingType,
            odometerKm, latitude, longitude, startBatteryKwh, endBatteryKwh,
            batteryEnergyGainedKwh, maxPowerKw, isUnseen);
    }

    private static double? Max(double? current, double? candidate) =>
        candidate is { } c && (current is not { } m || c > m) ? c : current;
}
