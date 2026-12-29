using System.Collections.Concurrent;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Services;
using Microsoft.Extensions.Caching.Memory;

namespace GarageStack.Api.Services;

/// <summary>
/// My world: reads a car's trips into traces, looks up the towns they ran through, and puts the two
/// together (<see cref="WorldMap"/>). Nothing runs in the background: a car nobody opens the page
/// for is never read or looked up.
/// </summary>
public sealed class WorldService(
    IWorldRepository world,
    ITripRepository trips,
    ITelemetryRepository telemetry,
    ICommutePlaceRepository places,
    NominatimApiClient towns,
    OverpassApiClient coasts,
    IMemoryCache cache,
    TimeProvider clock,
    ILogger<WorldService> logger)
{
    /// <summary>
    /// Trips read in one request. Each costs its fixes and its heights, so years of trips would hold
    /// the page for a long time the first time it is opened: it asks again for the next part.
    /// </summary>
    public const int MaxTripsPerRequest = 150;

    /// <summary>Lookups one request may do: each takes a second or more, as in <see cref="GeocodeService"/>.</summary>
    public const int MaxLookupsPerRequest = 3;

    /// <summary>A charge this far from home is one away from home, whichever street the car stands in.</summary>
    private const double AwayFromHomeKm = 5;

    /// <summary>
    /// How much telemetry one request reads for the first charge away from home. The search goes on
    /// with the next request, so the badge may turn up a few visits later on a long history.
    /// </summary>
    private static readonly TimeSpan ChargeWindow = TimeSpan.FromDays(92);

    private static readonly TimeSpan ChargeOverlap = TimeSpan.FromDays(2);

    // A question that failed on its own is left alone this long, so it does not hold up the others.
    private static readonly TimeSpan RetryFailedAfter = TimeSpan.FromHours(1);

    // Kept as they are read, so a request that is cut off does not start over.
    private const int TripsPerSave = 25;

    // Trips this many places apart in the log are still read in one go, over the ones between.
    private const int ReadOver = 5;

    // Further back than any car GarageStack has ever recorded.
    private static readonly DateTime Beginning = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    // Two tabs opening the page would read the same trips and ask about the same towns twice.
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> Reading = new();
    private static readonly SemaphoreSlim Asking = new(1, 1);

    private static SemaphoreSlim TurnOf(int vehicleId) => Reading.GetOrAdd(vehicleId, _ => new SemaphoreSlim(1, 1));

    public async Task<WorldView> GetAsync(Vehicle vehicle, TimeZoneInfo zone, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(vehicle, zone, ct);
        var marks = await world.ListMarksAsync(vehicle.Id, ct);
        var collections = await world.ListCollectionsAsync(vehicle.Id, ct);

        var seen = loaded.Map.Towns(marks);
        var feats = loaded.Map.Feats(await FirstChargeAwayAsync(vehicle, loaded, ct), seen);
        var ids = seen.Select(t => t.Id).ToHashSet();
        return new WorldView(
            loaded.Grid.Latitude,
            loaded.Map.Areas(),
            seen,
            feats,
            [.. collections.Select(c => ToDto(c, loaded.Atlas, ids))],
            loaded.TripsPending,
            towns.IsEnabled && loaded.Map.Unknown().Any());
    }

    /// <summary>What a trip added; null for one the car does not have, or that does not count.</summary>
    public async Task<WorldTripNews?> GetNewsAsync(Vehicle vehicle, long tripId, TimeZoneInfo zone, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(vehicle, zone, ct);
        // With trips still unread, what looks new may only be so because an older trip is missing.
        if (loaded.TripsPending > 0) return new WorldTripNews(0, [], [], PlacesPending: false);

        var seen = loaded.Map.Towns(await world.ListMarksAsync(vehicle.Id, ct));
        var feats = loaded.Map.Feats(await FirstChargeAwayAsync(vehicle, loaded, ct), seen);
        return loaded.Map.NewsOf(tripId, seen, feats) is { } news
            ? news with { PlacesPending = news.PlacesPending && towns.IsEnabled }
            : null;
    }

    public async Task<WorldAlbum> GetAlbumAsync(Vehicle vehicle, TimeZoneInfo zone, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(vehicle, zone, ct);
        var keepsakes = (await world.ListKeepsakesAsync(vehicle.Id, ct)).ToDictionary(k => k.TripId);
        var memorable = loaded.Map.Memorable(loaded.Map.Towns(await world.ListMarksAsync(vehicle.Id, ct)));
        var styles = loaded.Map.Styles();
        return new WorldAlbum(
            [.. loaded.Trips.Where(t => WhyKept(t) is not null).OrderByDescending(t => t.StartedAt).Select(trip =>
            {
                var keepsake = keepsakes.GetValueOrDefault(trip.Id);
                var (reason, badges) = WhyKept(trip)!.Value;
                var earned = loaded.Map.StyleOf(trip.Id);
                var (town, code) = loaded.Map.DestinationOf(trip.Id);
                return new WorldStamp(
                    trip.Id, trip.StartedAt, WorldMap.DistanceKm(trip), keepsake?.Title, town, code,
                    // A style another trip earned goes with that trip when it is hidden.
                    keepsake?.Style is { } chosen && styles.Contains(chosen) ? chosen : earned,
                    earned, keepsake?.PhotoId, trip.Notes,
                    loaded.Traces.GetValueOrDefault(trip.Id)?.Route ?? [],
                    reason, badges);
            })],
            styles);

        // A star wins from having been taken out, and what the driver chose from a mere badge, which
        // may move on to another trip.
        (StampReason Reason, IReadOnlyList<WorldFeat> Badges)? WhyKept(TripLogEntry trip)
        {
            var keepsake = keepsakes.GetValueOrDefault(trip.Id);
            var isLeftOut = keepsake?.IsLeftOut == true && !trip.IsFavourite;
            var isChosen = trip.IsFavourite || !isLeftOut && keepsake?.IsPersonal == true;
            if (!isLeftOut && memorable.TryGetValue(trip.Id, out var why) && !(isChosen && why.Reason == StampReason.Badge)) return why;
            return isChosen ? (StampReason.Chosen, []) : null;
        }
    }

    /// <summary>
    /// Asks the map about places the car has been where no town is known yet, a few at a time, and
    /// then whether the towns it stopped in are by the sea. Each town is asked about once, for good.
    /// </summary>
    public async Task<WorldLookup> LookUpAsync(Vehicle vehicle, long? tripId, CancellationToken ct = default)
    {
        if (!towns.IsEnabled) return new WorldLookup(Available: false, Found: 0, Pending: false);

        await Asking.WaitAsync(ct);
        try
        {
            var loaded = await LoadAsync(vehicle, TimeZoneInfo.Utc, ct);
            var now = clock.GetUtcNow().UtcDateTime;
            var areas = (await world.ListAreasAsync(now, ct)).ToList();
            var atlas = new TownAtlas(areas);
            var (asked, found) = (0, 0);
            foreach (var (latitude, longitude, isStop) in loaded.Map.Unknown(tripId))
            {
                // An earlier answer of this request may have covered it; one that failed waits its turn.
                if (!WorldMap.IsUnknown(atlas, latitude, longitude, isStop) || cache.TryGetValue(FailedKey(latitude, longitude), out _)) continue;
                if (asked++ == MaxLookupsPerRequest) return new WorldLookup(true, found, Pending: true);

                // Null means nothing can be asked just now, and the next would meet the same wall.
                if (await towns.TownAtAsync(latitude, longitude, now, ct) is not { } answer)
                    return new WorldLookup(true, found, Pending: true);
                if (answer.Count == 0)
                {
                    cache.Set(FailedKey(latitude, longitude), true, RetryFailedAfter);
                    continue;
                }

                var fresh = Fresh(answer, areas, latitude, longitude);
                await world.AddAreasAsync(fresh, now, ct);
                areas.AddRange(fresh);
                atlas = new TownAtlas(areas);
                found++;
            }

            if (asked > 0) return new WorldLookup(true, found, Pending: true);
            if (loaded.Map.CoastUnknown(tripId).FirstOrDefault(a => !cache.TryGetValue(FailedKey(a.TownKey), out _)) is not { } town)
                return new WorldLookup(true, 0, Pending: false);

            if (atlas.Outline(town.TownKey) is not { } outline
                || await coasts.HasCoastlineAsync(outline[0], ct) is not { } isCoastal)
            {
                // Its outline may be more than Overpass can handle: the next town gets a turn first.
                cache.Set(FailedKey(town.TownKey), true, RetryFailedAfter);
                return new WorldLookup(true, 0, Pending: true);
            }
            await world.SetCoastalAsync(town.Id, isCoastal, ct);
            return new WorldLookup(true, 1, Pending: true);
        }
        finally
        {
            Asking.Release();
        }
    }

    private static string FailedKey(double latitude, double longitude) => FormattableString.Invariant($"world-failed-{latitude:F4}-{longitude:F4}");

    private static string FailedKey(string townKey) => $"world-failed-{townKey}";

    /// <summary>
    /// What an answer adds to the areas known: not a boundary that is known already, and always
    /// something that holds the position, or it would be asked about again and again.
    /// </summary>
    private static List<TownArea> Fresh(
        IReadOnlyList<TownArea> answer, IReadOnlyList<TownArea> known, double latitude, double longitude)
    {
        foreach (var area in answer.Where(a => a is { IsTown: true, IsBox: true, OutlineJson: null }))
        {
            // Without a boundary of its own the answer is a part of a town, or a point in it: the
            // town next to it by that name, when there is one.
            area.TownKey = known
                .Where(k => k.OutlineJson is not null && (k.CountryCode, k.RegionCode, k.Region, k.Name) == (area.CountryCode, area.RegionCode, area.Region, area.Name))
                .MinBy(k => GeoHelper.Haversine(latitude, longitude, k.Middle.Latitude, k.Middle.Longitude))?.TownKey ?? area.TownKey;
        }

        var fresh = answer.Where(a => a.IsBox || !known.Any(k => !k.IsBox && k.TownKey == a.TownKey)).ToList();
        if (new TownAtlas(fresh).Find(latitude, longitude) is null) fresh.Add(TownAnswer.Beside(answer[0], latitude, longitude));
        return fresh;
    }

    /// <summary>The key of the town with this id, or null when there is none.</summary>
    public async Task<string?> TownKeyAsync(int townId, CancellationToken ct = default) =>
        new TownAtlas(await world.ListAreasAsync(clock.GetUtcNow().UtcDateTime, ct)).Town(townId)?.TownKey;

    /// <summary>The keys of the towns with these ids, in their order; null when one of them is none.</summary>
    public async Task<List<string>?> TownKeysAsync(IReadOnlyCollection<int> townIds, CancellationToken ct = default)
    {
        var atlas = new TownAtlas(await world.ListAreasAsync(clock.GetUtcNow().UtcDateTime, ct));
        var keys = townIds.Select(id => atlas.Town(id)?.TownKey).Distinct().ToList();
        return keys.Contains(null) ? null : [.. keys.OfType<string>()];
    }

    private static WorldCollection ToDto(TownCollection collection, TownAtlas atlas, HashSet<int> seen) =>
        new(collection.Id, collection.Name, [.. collection.TownKeys.Select(atlas.Town).OfType<TownArea>().Select(a => a.Id).Where(seen.Contains)]);

    private async Task<Loaded> LoadAsync(Vehicle vehicle, TimeZoneInfo zone, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var log = await trips.GetLogAsync(vehicle.Id, Beginning, now.AddDays(1), ct);
        List<TripLogEntry> counted = [.. log.Where(t => !t.IsHidden).OrderBy(t => t.StartedAt)];
        var grid = new HexGrid(counted.Count == 0 ? 0 : HexGrid.LatitudeFor(counted[0].StartLatitude));

        var (traces, pending) = await ReadTracesAsync(vehicle.Id, log, counted, grid, ct);
        // Until every trip is read, the map is of those that are: a trip without its fixes would put
        // its towns in the wrong order.
        if (pending > 0) counted = [.. counted.Where(t => traces.ContainsKey(t.Id))];

        var atlas = new TownAtlas(await world.ListAreasAsync(now, ct));
        var hidden = log.Where(t => t.IsHidden).Select(t => t.StartedAt);
        return new Loaded(new WorldMap(counted, traces, atlas, grid, zone, now, hidden), grid, atlas, counted, traces, pending);
    }

    private async Task<(Dictionary<long, TripTrace> Traces, int Pending)> ReadTracesAsync(
        int vehicleId, IReadOnlyList<TripLogEntry> log, IReadOnlyList<TripLogEntry> counted, HexGrid grid, CancellationToken ct)
    {
        var turn = TurnOf(vehicleId);
        await turn.WaitAsync(ct);
        try
        {
            var traces = (await world.ListTracesAsync(vehicleId, ct)).ToDictionary(t => t.TripId);
            var known = log.Select(t => t.Id).ToHashSet();
            if (traces.Keys.Where(id => !known.Contains(id)).ToList() is { Count: > 0 } gone)
                await world.DeleteTracesAsync(vehicleId, gone, ct);

            var order = log.OrderBy(t => t.StartedAt).Select((t, i) => (t.Id, i)).ToDictionary(t => t.Id, t => t.i);
            var stale = counted.Where(t => traces.GetValueOrDefault(t.Id)?.Stamp != TripTraces.StampOf(t, grid)).ToList();
            // The oldest first: what a trip discovered goes by the trips before it.
            foreach (var batch in Batches([.. stale.Take(MaxTripsPerRequest)], order))
            {
                // The routes first and the heights after: they come from the same connection, which
                // answers one question at a time.
                var wanted = batch.Select(t => t.Id).ToHashSet();
                var points = new Dictionary<long, IReadOnlyList<TripPoint>>(batch.Count);
                await foreach (var route in trips.GetRoutesAsync(vehicleId, batch[0].StartedAt, batch[^1].StartedAt.AddTicks(10), ct))
                {
                    if (wanted.Contains(route.Id)) points[route.Id] = route.Points;
                }

                var read = new List<TripTrace>(batch.Count);
                foreach (var trip in batch)
                {
                    // Without points: a trip whose fixes cannot be read. Kept all the same, or it would
                    // be tried again on every request.
                    read.Add(TripTraces.Build(
                        vehicleId, trip, grid, points.GetValueOrDefault(trip.Id),
                        await telemetry.GetElevationsAsync(vehicleId, trip.StartedAt, trip.EndedAt, ct)));
                }

                await world.SaveTracesAsync(vehicleId, read, ct);
                foreach (var trace in read) traces[trace.TripId] = trace;
                logger.LogDebug("Read {Read} trips for My world", read.Count);
            }

            var pending = stale.Skip(MaxTripsPerRequest).ToList();
            foreach (var trip in pending) traces.Remove(trip.Id);
            return (traces, pending.Count);
        }
        finally
        {
            turn.Release();
        }
    }

    // Splits trips into parts that lie close together in the log: a trip edited years back and today's
    // are read apart, rather than with every route between them.
    private static IEnumerable<List<TripLogEntry>> Batches(IReadOnlyList<TripLogEntry> stale, IReadOnlyDictionary<long, int> order)
    {
        var batch = new List<TripLogEntry>();
        foreach (var trip in stale)
        {
            if (batch.Count == TripsPerSave || batch.Count > 0 && order[trip.Id] - order[batch[^1].Id] > ReadOver)
            {
                yield return batch;
                batch = [];
            }
            batch.Add(trip);
        }
        if (batch.Count > 0) yield return batch;
    }

    private async Task<(DateTime At, double Latitude, double Longitude)?> FirstChargeAwayAsync(Vehicle vehicle, Loaded loaded, CancellationToken ct)
    {
        if (loaded.Trips.Count == 0 || !VehicleTypeHelper.CanCharge(VehicleTypeHelper.GetVehicleType(vehicle))) return null;

        // One search a car at a time: two pages opened at once would read the same telemetry.
        var turn = TurnOf(vehicle.Id);
        await turn.WaitAsync(ct);
        try
        {
            return await SearchChargeAwayAsync(vehicle, loaded, ct);
        }
        finally
        {
            turn.Release();
        }
    }

    private async Task<(DateTime At, double Latitude, double Longitude)?> SearchChargeAwayAsync(Vehicle vehicle, Loaded loaded, CancellationToken ct)
    {
        var saved = (await places.ListAsync(vehicle.Id, ct)).FirstOrDefault(p => p.Kind == CommutePlaceKind.Home);
        var search = await world.GetChargeAwayAsync(vehicle.Id, ct);
        // Told where home is, there is no need to go by where the car stops most: look again.
        if (search is null || saved is not null && !search.HomeWasSaved)
        {
            search = new ChargeAwaySearch
            {
                VehicleId = vehicle.Id,
                HomeWasSaved = saved is not null,
                SearchedUntil = await telemetry.GetFirstGpsFixAtAsync(vehicle.Id, ct) ?? loaded.Trips[0].StartedAt,
            };
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (search.FoundAt is null && (saved is null ? loaded.Map.UsualStop() : (saved.Latitude, saved.Longitude)) is { } home)
        {
            var to = search.SearchedUntil + ChargeWindow < now ? search.SearchedUntil + ChargeWindow : now;
            var found = (await telemetry.GetChargeSessionsAsync(vehicle.Id, search.SearchedUntil, to, ct))
                .OrderBy(s => s.StartedAt)
                .FirstOrDefault(s => s is { Latitude: { } latitude, Longitude: { } longitude }
                    && GeoHelper.Haversine(home.Latitude, home.Longitude, latitude, longitude) > AwayFromHomeKm);
            (search.FoundAt, search.Latitude, search.Longitude) = (found?.StartedAt, found?.Latitude, found?.Longitude);
            // A charge under way may still be missing its position: the last days are read again.
            var overlap = now - ChargeOverlap;
            search.SearchedUntil = to < overlap ? to : overlap > search.SearchedUntil ? overlap : search.SearchedUntil;
            await world.SaveChargeAwayAsync(search, ct);
        }
        return search is { FoundAt: { } at, Latitude: { } atLatitude, Longitude: { } atLongitude } ? (at, atLatitude, atLongitude) : null;
    }

    private sealed record Loaded(
        WorldMap Map, HexGrid Grid, TownAtlas Atlas, IReadOnlyList<TripLogEntry> Trips,
        IReadOnlyDictionary<long, TripTrace> Traces, int TripsPending);
}

/// <summary>How a round of looking up towns went.</summary>
/// <param name="Available">False when looking up places is switched off for this deployment, so a client can stop asking.</param>
/// <param name="Found">How many answers came in; 0 with <paramref name="Pending"/> means the map service could not be asked just now.</param>
/// <param name="Pending">Whether there is more to ask.</param>
public sealed record WorldLookup(bool Available, int Found, bool Pending);
