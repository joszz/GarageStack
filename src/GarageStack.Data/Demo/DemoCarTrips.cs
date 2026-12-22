using System.Runtime.CompilerServices;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Data.Demo;

/// <summary>
/// One demo car's fixed trips, and what a visitor does to them. Demo mode runs no Worker, so nothing
/// is ever recorded: saving is a no-op and the recording line is never set. What a visitor records
/// in the trip log is kept in memory for as long as the demo runs. <see cref="DemoTripRepository"/>
/// keeps one of these for each car, so the vehicle id each method takes is always this car's.
/// </summary>
internal sealed class DemoCarTrips(DemoTrips trips) : ITripRepository
{
    private readonly Lock _lock = new();
    private readonly Dictionary<long, TripLogEntry> _log = trips.Log.ToDictionary(e => e.Id);

    // The trips a visitor chose a purpose for, as Trip.PurposeIsManual records it for real trips.
    private readonly HashSet<long> _manual = [.. trips.Log.Where(e => e.Purpose is not null).Select(e => e.Id)];

    // Trips a visitor hid, and the ones joined into the trip before them: both stay off the map.
    private readonly HashSet<long> _gone = [];

    // The routes a visitor edited, and when, by trip id.
    private readonly Dictionary<long, (IReadOnlyList<TripPoint> Points, DateTime At)> _routes = [];

    // Joined trips' routes as recorded: the two trips' recorded routes one after the other.
    private readonly Dictionary<long, IReadOnlyList<TripPoint>> _joined = [];

    // The two trips each joined trip was made from, as they were, as Trip.JoinedFromJson keeps them.
    private readonly Dictionary<long, DemoJoin> _unjoin = [];

    // The places as last passed to RelabelCommutesAsync (at start by DemoSeeder.LabelTripsAsync, then
    // by the API after each change), for a join to label by, as the real repository reads them from
    // the database.
    private IReadOnlyList<CommutePlace> _places = [];

    // Who drove each trip a phone went along on or someone named a driver for, as Trip keeps it.
    private readonly Dictionary<long, TripDriverLabel> _labels =
        trips.Phones.ToDictionary(p => p.Key, p => TripDriverLabel.None with { Phones = p.Value });

    // The drivers as last passed to RelabelDriversAsync (at start by DemoSeeder.LabelTripsAsync, then
    // by the API after each change), for an undone join to be labelled by.
    private IReadOnlyList<VehicleDriver> _drivers = [];

    public Task<IReadOnlyList<TripDto>> GetTripsAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<TripDto>>(
                [.. trips.All
                    .Where(t => t.StartedAt >= from && t.StartedAt < to && (t.Id is not { } id || !_gone.Contains(id)))
                    .Select((t, i) => Current(t) with { Index = i })]);
        }
    }

    public async Task<IReadOnlyList<TripSummaryDto>> GetSummariesAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default) =>
        [.. (await GetTripsAsync(vehicleId, from, to, ct)).Select(t => t.ToSummary())];

    // Every demo trip carries its fixes, so there is nothing to fill in.
    public Task<int> FillSpeedFiguresAsync(int batchSize, CancellationToken ct = default) => Task.FromResult(0);

    // Every demo trip carries what it used (DemoTrips), so there is nothing to fill in.
    public Task<int> FillCounterUseAsync(int batchSize, CancellationToken ct = default) => Task.FromResult(0);

    // The demo's fixed timeline ends with the trip the car is driving, or its last one while it is
    // parked, whatever the clock says.
    public Task<TripDto?> GetLatestAsync(int vehicleId, DateTime now, CancellationToken ct = default) =>
        Task.FromResult<TripDto?>(trips.All.Count > 0 ? trips.All[^1] with { Index = 0 } : null);

    public Task<DateTime?> GetRecordedUntilAsync(int vehicleId, CancellationToken ct = default) =>
        Task.FromResult<DateTime?>(null);

    public Task SaveRecordedAsync(int vehicleId, IReadOnlyList<RecordedTrip> trips, DateTime recordedUntil, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<TripLogEntry>> GetLogAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<TripLogEntry>>(
                [.. _log.Values.Where(e => e.StartedAt >= from && e.StartedAt < to).OrderBy(e => e.StartedAt)]);
        }
    }

    public Task<IReadOnlyList<TripLogEntry>> GetLogEntriesAsync(int vehicleId, IReadOnlyCollection<long> ids, CancellationToken ct = default)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<TripLogEntry>>(
                [.. ids.Distinct().Select(id => _log.GetValueOrDefault(id)).OfType<TripLogEntry>()]);
        }
    }

    public Task<TripLogEntry?> SetPurposeAndNotesAsync(int vehicleId, long id, TripPurpose? purpose, string? notes, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (!_log.TryGetValue(id, out var entry)) return Task.FromResult<TripLogEntry?>(null);
            var updated = entry with { Notes = notes };
            if (entry.Purpose != purpose)
            {
                _manual.Add(id);
                updated = updated with { Purpose = purpose, PurposeIsAutomatic = false };
            }
            _log[id] = updated;
            return Task.FromResult<TripLogEntry?>(updated);
        }
    }

    public Task<int> SetPurposeAsync(int vehicleId, IReadOnlyCollection<long> ids, TripPurpose? purpose, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var changed = 0;
            foreach (var id in ids.Distinct())
            {
                if (!_log.TryGetValue(id, out var entry)) continue;
                _log[id] = entry with { Purpose = purpose, PurposeIsAutomatic = false };
                _manual.Add(id);
                changed++;
            }

            return Task.FromResult(changed);
        }
    }

    public Task<CommuteRelabel> RelabelCommutesAsync(int vehicleId, IReadOnlyList<CommutePlace> places, CancellationToken ct = default)
    {
        lock (_lock)
        {
            _places = places;
            int marked = 0, cleared = 0;
            foreach (var entry in _log.Values.Where(e => !_manual.Contains(e.Id)).ToList())
            {
                var purpose = CommuteRule.AutomaticPurpose(
                    entry.StartLatitude, entry.StartLongitude, entry.EndLatitude, entry.EndLongitude, places);
                if (purpose == entry.Purpose) continue;

                _log[entry.Id] = entry with { Purpose = purpose, PurposeIsAutomatic = purpose is not null };
                if (purpose is null) cleared++;
                else marked++;
            }

            return Task.FromResult(new CommuteRelabel(marked, cleared));
        }
    }

    public Task<int> RelabelDriversAsync(int vehicleId, IReadOnlyList<VehicleDriver> drivers, CancellationToken ct = default)
    {
        lock (_lock)
        {
            _drivers = drivers;
            var changed = 0;
            foreach (var entry in _log.Values.ToList())
            {
                var current = Label(entry.Id);
                var label = TripDrivers.Relabel(current, drivers);
                if (TripDrivers.Same(current, label)) continue;
                _log[entry.Id] = WithDriver(entry, label);
                changed++;
            }
            return Task.FromResult(changed);
        }
    }

    public Task<TripLogEntry?> SetDriverAsync(int vehicleId, long id, int? driverId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (!_log.TryGetValue(id, out var entry)) return Task.FromResult<TripLogEntry?>(null);
            return Task.FromResult<TripLogEntry?>(_log[id] = WithDriver(entry, TripDrivers.Choose(Label(id), driverId)));
        }
    }

    private TripDriverLabel Label(long id) => _labels.GetValueOrDefault(id) ?? TripDriverLabel.None;

    // The entry with who drove it, kept for the trip as Trip keeps it.
    private TripLogEntry WithDriver(TripLogEntry entry, TripDriverLabel label)
    {
        _labels[entry.Id] = label;
        return entry with
        {
            DriverId = label.DriverId,
            DriverIsAutomatic = label.DriverId is not null && !label.IsManual,
            OnBoardDriverIds = label.OnBoard,
        };
    }

    public Task<TripLogEntry?> SetHiddenAsync(int vehicleId, long id, bool hidden, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (!_log.TryGetValue(id, out var entry)) return Task.FromResult<TripLogEntry?>(null);
            if (hidden) _gone.Add(id);
            else _gone.Remove(id);
            return Task.FromResult<TripLogEntry?>(_log[id] = entry with { IsHidden = hidden });
        }
    }

    public Task<TripLogEntry?> SetFavouriteAsync(int vehicleId, long id, bool favourite, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (!_log.TryGetValue(id, out var entry)) return Task.FromResult<TripLogEntry?>(null);
            return Task.FromResult<TripLogEntry?>(_log[id] = entry with { IsFavourite = favourite });
        }
    }

    public Task<IReadOnlyList<TripLogEntry>> GetRouteRunsAsync(int vehicleId, FavouriteRoute route, CancellationToken ct = default)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<TripLogEntry>>(
                [.. _log.Values.Where(e => !e.IsHidden && FavouriteRouteRule.Matches(route, e)).OrderBy(e => e.StartedAt)]);
        }
    }

    // The joined trip is what TripJoin makes of the two, as for a real join.
    public Task<TripMergeResult> MergeWithNextAsync(int vehicleId, long id, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (!_log.TryGetValue(id, out var first)) return Task.FromResult(new TripMergeResult(TripMergeOutcome.NotFound));
            var second = _log.Values.Where(e => e.StartedAt > first.StartedAt).MinBy(e => e.StartedAt);
            if (second is null) return Task.FromResult(new TripMergeResult(TripMergeOutcome.NoNextTrip));

            var joined = TripJoin.Join(Part(first), Part(second), _places);
            var undo = new DemoJoin(State(first), State(second));
            var merged = first with
            {
                EndedAt = second.EndedAt,
                DistanceKm = joined.DistanceKm,
                EndLatitude = second.EndLatitude,
                EndLongitude = second.EndLongitude,
                OdometerEndKm = second.OdometerEndKm,
                BatteryEndSocPercent = second.BatteryEndSocPercent,
                BatteryEndHvSocKwh = second.BatteryEndHvSocKwh,
                BatteryEndHvTotalCapacityKwh = second.BatteryEndHvTotalCapacityKwh,
                EndPlace = second.EndPlace,
                IsHidden = joined.IsHidden,
                IsFavourite = joined.IsFavourite,
                Notes = joined.Notes,
                Purpose = joined.Purpose,
                PurposeIsAutomatic = joined.Purpose is not null && !joined.PurposeIsManual,
                IsEdited = joined.EditedAt is not null,
                IsUnseen = UnseenTrip.IsUnseen(joined.Points),
                MaxSpeedKmh = joined.MaxSpeedKmh,
                AvgMovingSpeedKmh = joined.AvgMovingSpeedKmh,
                PhoneFusionAt = joined.PhoneFusionAt,
                CounterUsed = joined.CounterUsed,
                IsJoined = true,
            };
            _log[id] = merged = WithDriver(merged, joined.Driver);
            _log.Remove(second.Id);
            _labels.Remove(second.Id);
            _gone.Add(second.Id);
            _routes.Remove(second.Id);
            _joined.Remove(second.Id);
            _unjoin.Remove(second.Id);
            _unjoin[id] = undo;
            _joined[id] = joined.OriginalPoints ?? joined.Points;
            if (joined.OriginalPoints is not null) _routes[id] = (joined.Points, joined.EditedAt!.Value);
            else _routes.Remove(id);
            if (joined.IsHidden) _gone.Add(id);
            else _gone.Remove(id);
            if (joined.PurposeIsManual) _manual.Add(id);
            else _manual.Remove(id);
            return Task.FromResult(new TripMergeResult(TripMergeOutcome.Merged, merged));
        }
    }

    public Task<TripUnjoinResult> UnjoinAsync(int vehicleId, long id, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (!_log.ContainsKey(id)) return Task.FromResult(new TripUnjoinResult(TripUnjoinOutcome.NotFound));
            if (!_unjoin.TryGetValue(id, out var join)) return Task.FromResult(new TripUnjoinResult(TripUnjoinOutcome.NotJoined));

            // As for a real undo: no other trip may have moved into the time the two would take again.
            var (from, until) = (join.First.Entry.StartedAt, join.Second.Entry.EndedAt);
            if (_log.Values.Any(e => e.Id != id && e.StartedAt < until && e.EndedAt > from))
                return Task.FromResult(new TripUnjoinResult(TripUnjoinOutcome.Overlaps));

            TripLogEntry[] restored = [Restore(join.First), Restore(join.Second)];
            return Task.FromResult(new TripUnjoinResult(TripUnjoinOutcome.Unjoined, restored));
        }
    }

    // A trip in the trip log and everything kept beside it, as it was just before a join.
    private sealed record DemoTripState(
        TripLogEntry Entry,
        bool Manual,
        bool Gone,
        (IReadOnlyList<TripPoint> Points, DateTime At)? Route,
        IReadOnlyList<TripPoint>? Joined,
        DemoJoin? Join,
        TripDriverLabel Driver);

    private sealed record DemoJoin(DemoTripState First, DemoTripState Second);

    private DemoTripState State(TripLogEntry entry) => new(
        entry,
        _manual.Contains(entry.Id),
        _gone.Contains(entry.Id),
        _routes.TryGetValue(entry.Id, out var route) ? route : null,
        _joined.GetValueOrDefault(entry.Id),
        _unjoin.GetValueOrDefault(entry.Id),
        Label(entry.Id));

    // Puts a trip back as it was, its purpose labelled again as a real undo does.
    private TripLogEntry Restore(DemoTripState state)
    {
        var id = state.Entry.Id;
        Toggle(_manual, id, state.Manual);
        Toggle(_gone, id, state.Gone);
        if (state.Route is { } route) _routes[id] = route;
        else _routes.Remove(id);
        if (state.Joined is { } joined) _joined[id] = joined;
        else _joined.Remove(id);
        if (state.Join is { } join) _unjoin[id] = join;
        else _unjoin.Remove(id);

        var entry = state.Entry;
        var purpose = TripUnjoin.Purpose(
            entry.Purpose, state.Manual, entry.StartLatitude, entry.StartLongitude, entry.EndLatitude, entry.EndLongitude, _places);
        // Labelled by today's drivers, as a real undo does: they may have changed since the join.
        return _log[id] = WithDriver(
            entry with { Purpose = purpose, PurposeIsAutomatic = purpose is not null && !state.Manual },
            TripDrivers.Relabel(state.Driver, _drivers));
    }

    private static void Toggle(HashSet<long> set, long id, bool on)
    {
        if (on) set.Add(id);
        else set.Remove(id);
    }

    // A trip log entry as TripJoin takes it: with its route as the visitor left it, and as the
    // timeline recorded it when they edited it.
    private TripJoinPart Part(TripLogEntry entry)
    {
        var edited = _routes.TryGetValue(entry.Id, out var route);
        return new(
            entry.DistanceKm, entry.StartLatitude, entry.StartLongitude, entry.EndLatitude, entry.EndLongitude,
            CurrentPoints(entry.Id),
            edited ? RecordedPoints(entry.Id) : null,
            entry.IsHidden, entry.Notes, entry.Purpose, _manual.Contains(entry.Id),
            PhoneFusion: null, entry.PhoneFusionAt, edited ? route.At : null, entry.CounterUsed, entry.IsFavourite,
            Label(entry.Id));
    }

    public async IAsyncEnumerable<TripRoute> GetRoutesAsync(int vehicleId, DateTime from, DateTime to, [EnumeratorCancellation] CancellationToken ct = default)
    {
        List<TripRoute> routes;
        lock (_lock)
        {
            routes = [.. _log.Values
                .Where(e => e.StartedAt >= from && e.StartedAt < to)
                .OrderBy(e => e.StartedAt)
                .Select(e => Recorded(e.Id))
                .OfType<TripDto>()
                .Select(recorded => Editor(recorded))
                .Select(editor => new TripRoute(editor.Id, editor.Points, editor.OriginalPoints, editor.EditedAt))];
        }
        foreach (var route in routes)
        {
            ct.ThrowIfCancellationRequested();
            yield return route;
        }
        await Task.CompletedTask;
    }

    public Task<TripEditResult> GetEditorAsync(int vehicleId, long id, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (Recorded(id) is not { } recorded) return Task.FromResult(new TripEditResult(TripEditOutcome.NotFound));
            return Task.FromResult(new TripEditResult(TripEditOutcome.Ok, Editor(recorded)));
        }
    }

    public Task<TripEditResult> SetPointsAsync(int vehicleId, long id, IReadOnlyList<TripPointInput>? points, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (Recorded(id) is not { } recorded) return Task.FromResult(new TripEditResult(TripEditOutcome.NotFound));

            var (previous, next) = Neighbours(recorded);
            if (TripEdit.TryBuild(points, recorded.Points, previous?.EndedAt, NotAfter(next), out var built) is { } problem)
                return Task.FromResult(new TripEditResult(TripEditOutcome.Invalid, Problem: problem));

            _routes[id] = (built, DateTime.UtcNow);
            ApplyRoute(id, built, edited: true);
            return Task.FromResult(new TripEditResult(TripEditOutcome.Ok, Editor(recorded)));
        }
    }

    public Task<TripEditResult> ResetPointsAsync(int vehicleId, long id, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (Recorded(id) is not { } recorded) return Task.FromResult(new TripEditResult(TripEditOutcome.NotFound));

            if (_routes.Remove(id)) ApplyRoute(id, recorded.Points, edited: false);
            return Task.FromResult(new TripEditResult(TripEditOutcome.Ok, Editor(recorded)));
        }
    }

    // A trip's fixes as a visitor left them, or none for a trip the timeline does not hold.
    private IReadOnlyList<TripPoint> CurrentPoints(long id) =>
        trips.All.FirstOrDefault(t => t.Id == id) is { } recorded ? Current(recorded).Points : [];

    // A trip's route as recorded: the timeline's, or the two joined trips' one after the other.
    private IReadOnlyList<TripPoint> RecordedPoints(long id) =>
        _joined.TryGetValue(id, out var joined) ? joined : trips.All.First(t => t.Id == id).Points;

    // A finished demo trip still in the log, as recorded.
    private TripDto? Recorded(long id) =>
        _log.ContainsKey(id) && trips.All.FirstOrDefault(t => t.Id == id) is { } timeline
            ? _joined.TryGetValue(id, out var joined) ? TripEdit.Summarize(joined, id) with { Index = timeline.Index } : timeline
            : null;

    // The trip as a visitor left it: their route when they edited one, or the joined route. Its
    // distance is the trip log's, as the real repository serves one distance for both.
    private TripDto Current(TripDto recorded)
    {
        if (recorded.Id is not { } id) return recorded;
        var points = _routes.TryGetValue(id, out var route) ? route.Points : _joined.GetValueOrDefault(id);
        if (points is null) return recorded;
        var current = TripEdit.Summarize(points, id) with { Index = recorded.Index };
        return _log.TryGetValue(id, out var entry) ? current with { DistanceKm = entry.DistanceKm } : current;
    }

    // The finished trips either side, by where they start now. The trip being driven stands in for
    // the recording line: no edit may run into it.
    private (TripDto? Previous, TripDto? Next) Neighbours(TripDto recorded)
    {
        var finished = trips.All
            .Where(t => t.Id is { } other && other != recorded.Id && _log.ContainsKey(other))
            .Select(Current)
            .ToList();
        var start = Current(recorded).StartedAt;
        return (finished.Where(t => t.StartedAt < start).MaxBy(t => t.StartedAt),
                finished.Where(t => t.StartedAt > start).MinBy(t => t.StartedAt));
    }

    private DateTime? NotAfter(TripDto? next) =>
        next?.StartedAt ?? trips.All.LastOrDefault(t => t.Id is null)?.StartedAt;

    // The demo has no parked fixes, so the car stood where the trips either side end and start.
    private TripEditor Editor(TripDto recorded)
    {
        var current = Current(recorded);
        var edited = _routes.TryGetValue(recorded.Id!.Value, out var route) ? route : default;
        var (previous, next) = Neighbours(recorded);
        var first = current.Points[0];
        var last = current.Points[^1];

        var previousStop = previous is null
            ? null
            : TripEdit.Departing(previous.Points[^1], TripAnchor.Departure(previous.Points[^1], first, null));
        var nextStop = next is null ? null : TripEdit.Arriving(last, next.Points[0], isParkedFix: false);

        return TripEdit.Editor(
            recorded.Id!.Value, current.Points, edited.Points is null ? null : recorded.Points, edited.Points is null ? null : edited.At,
            previousStop, nextStop, previous?.EndedAt, NotAfter(next));
    }

    // The trip log follows the route, as the saved trip's row does. The demo labels commutes only
    // when home or work move, so the purpose stays.
    private void ApplyRoute(long id, IReadOnlyList<TripPoint> points, bool edited)
    {
        var entry = _log[id];
        var trip = TripEdit.Summarize(points, id);
        _log[id] = entry with
        {
            StartedAt = trip.StartedAt,
            EndedAt = trip.EndedAt,
            DistanceKm = trip.DistanceKm,
            StartLatitude = points[0].Latitude,
            StartLongitude = points[0].Longitude,
            EndLatitude = points[^1].Latitude,
            EndLongitude = points[^1].Longitude,
            StartPlace = TripEdit.AddressMoved(entry.StartLatitude, entry.StartLongitude, points[0]) ? null : entry.StartPlace,
            EndPlace = TripEdit.AddressMoved(entry.EndLatitude, entry.EndLongitude, points[^1]) ? null : entry.EndPlace,
            IsEdited = edited,
            IsUnseen = UnseenTrip.IsUnseen(points),
            MaxSpeedKmh = trip.MaxSpeedKmh,
            AvgMovingSpeedKmh = trip.AvgMovingSpeedKmh,
        };

        // As a real save does: a purpose nobody chose follows where the trip now starts and ends.
        if (!_manual.Contains(id))
        {
            var purpose = CommuteRule.AutomaticPurpose(
                points[0].Latitude, points[0].Longitude, points[^1].Latitude, points[^1].Longitude, _places);
            _log[id] = _log[id] with { Purpose = purpose, PurposeIsAutomatic = purpose is not null };
        }
    }

    public Task SavePlacesAsync(int vehicleId, IReadOnlyList<TripPlaces> places, CancellationToken ct = default)
    {
        lock (_lock)
        {
            foreach (var place in places)
            {
                if (!_log.TryGetValue(place.Id, out var entry)) continue;
                _log[place.Id] = entry with
                {
                    StartPlace = place.StartPlace ?? entry.StartPlace,
                    EndPlace = place.EndPlace ?? entry.EndPlace,
                };
            }
        }

        return Task.CompletedTask;
    }
}
