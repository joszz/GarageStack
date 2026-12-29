using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// My world, worked out from a car's trips: which hexagons and towns it has been in, since when and
/// how often, and the badges and stamp styles that earned. Nothing of it is stored, so hiding,
/// joining or editing a trip shows here at once. Every rule goes by the car's own trips and by what
/// the map knows of the towns: none by a country, so it works the same wherever the car lives.
/// </summary>
public sealed class WorldMap
{
    /// <summary>Climbing or coming down this much makes a mountain drive, whatever the height it starts at.</summary>
    public const double MountainM = 500;

    /// <summary>How far above the height the car lives at its highest point has to be to earn the badge.</summary>
    public const double HighAboveHomeM = 300;

    public const double KmPerMile = 1.609344;

    private const int ReunionDays = 180;
    private const double NightShare = 0.5;

    // A town whose corner the car cut by a single hexagon was hardly driven through, and the
    // simplified boundaries are not exact enough to say it was.
    private const int PassageAreas = 2;

    // For the album: how far a trip has to go to be the longest yet, and how long it has to be since
    // the last one to the sea, the hills or another region. Who drives there every week, or lives
    // there, would have an album of nothing else.
    private const double LongTripKm = 100;
    private static readonly TimeSpan RareAfter = TimeSpan.FromDays(30);

    private const int TripsPerTown = 5;
    private const double StopKnownWithinKm = 1;

    // The steps with a picture of their own come first; past the last of those the badge keeps its
    // picture and only the highest step reached is shown (see TopSteps).
    private static readonly int[] AreaSteps = [500, 1_000, 2_500, 5_000, 10_000, 25_000, 50_000];
    private static readonly int[] DistanceSteps = [1_000, 5_000, 10_000, 25_000, 50_000, 100_000, 150_000, 200_000, 300_000, 500_000];
    private static readonly int[] TownSteps = [10, 25, 50, 100, 250, 500];

    private readonly TimeZoneInfo _zone;
    private readonly DateTime _now;
    private readonly List<DateTime> _departures;
    private readonly HexGrid _grid;
    private readonly TownAtlas _atlas;
    private readonly List<Drive> _drives;
    private readonly Dictionary<HexCell, AreaState> _areas = [];
    private readonly Dictionary<string, TownState> _towns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _regions = new(StringComparer.Ordinal);

    /// <param name="trips">The car's trips that count: the caller leaves hidden ones out.</param>
    /// <param name="traces">What was read off them, by trip id; a trip without one only counts by its ends.</param>
    /// <param name="atlas">The towns known so far.</param>
    /// <param name="grid">The grid the traces were read on.</param>
    /// <param name="zone">The clock the days go by.</param>
    /// <param name="departures">When trips that do not count left: a hidden trip ends the stay before it all the same.</param>
    /// <param name="now">The time now, UTC: until when the car has been where its last trip ended.</param>
    public WorldMap(
        IEnumerable<TripLogEntry> trips, IReadOnlyDictionary<long, TripTrace> traces, TownAtlas atlas, HexGrid grid,
        TimeZoneInfo zone, DateTime now, IEnumerable<DateTime>? departures = null)
    {
        (_atlas, _grid, _zone, _now) = (atlas, grid, zone, now);
        _departures = [.. (departures ?? []).Order()];

        var townOfCell = new Dictionary<HexCell, TownArea?>();
        TownArea? TownOfCell(HexCell cell)
        {
            if (townOfCell.TryGetValue(cell, out var known)) return known;
            var (latitude, longitude) = grid.CentreOf(cell);
            return townOfCell[cell] = atlas.Find(latitude, longitude);
        }

        _drives = [.. trips.OrderBy(t => t.StartedAt).ThenBy(t => t.Id).Select(trip =>
        {
            var trace = traces.GetValueOrDefault(trip.Id);
            HexCell[] cells = trace is null
                ? [.. new[] { grid.CellOf(trip.StartLatitude, trip.StartLongitude), grid.CellOf(trip.EndLatitude, trip.EndLongitude) }.Distinct()]
                : [.. trace.Cells.Select(HexCell.Unpack)];
            return new Drive(
                trip, trace, cells, [.. cells.Select(TownOfCell)],
                atlas.Find(trip.StartLatitude, trip.StartLongitude), atlas.Find(trip.EndLatitude, trip.EndLongitude));
        })];

        foreach (var drive in _drives) Explore(drive);
        FollowStays();
        MarkDebuts();
        MarkReunions();
    }

    /// <summary>How far a trip went, as the trip log counts it: by the odometer when it was read at both ends.</summary>
    public static double DistanceKm(TripLogEntry trip) =>
        trip is { OdometerStartKm: { } start, OdometerEndKm: { } end } && end >= start ? end - start : trip.DistanceKm;

    /// <summary>
    /// Where no town is known yet, where the car stopped before where it only drove, the newest
    /// first: what to ask the map about next. Only of <paramref name="tripId"/> when given.
    /// </summary>
    public IEnumerable<(double Latitude, double Longitude, bool IsStop)> Unknown(long? tripId = null)
    {
        var drives = _drives.Where(d => tripId is null || d.Trip.Id == tripId).Reverse().ToList();
        foreach (var drive in drives)
        {
            if (IsUnknown(drive.EndArea, drive.Trip.EndLatitude, drive.Trip.EndLongitude))
                yield return (drive.Trip.EndLatitude, drive.Trip.EndLongitude, true);
            if (IsUnknown(drive.StartArea, drive.Trip.StartLatitude, drive.Trip.StartLongitude))
                yield return (drive.Trip.StartLatitude, drive.Trip.StartLongitude, true);
        }
        foreach (var drive in drives)
        {
            for (var i = 0; i < drive.Cells.Length; i++)
                if (drive.CellAreas[i] is null && _grid.CentreOf(drive.Cells[i]) is var (latitude, longitude)) yield return (latitude, longitude, false);
        }
    }

    // A wide box is a guess for the kilometres round the position that was asked about. Good enough
    // for passing by, but where the car stopped is worth asking after: that may be a village.
    private static bool IsUnknown(TownArea? area, double latitude, double longitude) =>
        area is null
        || area.IsWideBox && GeoHelper.Haversine(latitude, longitude, area.Middle.Latitude, area.Middle.Longitude) > StopKnownWithinKm;

    /// <summary>Whether <paramref name="atlas"/> leaves a position of <see cref="Unknown"/> still to be asked about.</summary>
    public static bool IsUnknown(TownAtlas atlas, double latitude, double longitude, bool isStop) =>
        atlas.Find(latitude, longitude) is not { } area || isStop && IsUnknown(area, latitude, longitude);

    /// <summary>The towns the car stopped in whose coast has not been looked up yet, each as the area with its boundary.</summary>
    public IEnumerable<TownArea> CoastUnknown(long? tripId = null) =>
        _drives.Where(d => tripId is null || d.Trip.Id == tripId).Reverse()
            .Select(d => d.EndArea).OfType<TownArea>().Where(a => a.IsTown).Select(a => a.TownKey).Distinct()
            .Select(_atlas.Town).OfType<TownArea>()
            .Where(a => a.OutlineJson is not null && a.IsCoastal is null);

    public IReadOnlyList<WorldArea> Areas() =>
        [.. _areas.Select(a => new WorldArea(a.Key.Q, a.Key.R, a.Value.FirstOn, a.Value.Days))];

    /// <summary>The towns, the one the car was last new to first.</summary>
    /// <param name="marks">What the driver made of them.</param>
    public IReadOnlyList<WorldTown> Towns(IEnumerable<TownMark> marks)
    {
        var byKey = marks.ToDictionary(m => m.TownKey, StringComparer.Ordinal);
        // Counted from the first town on, so a stamp keeps its inks as the car comes to new ones.
        var stamped = new Dictionary<TownVisitKind, int>();
        return [.. _towns.Values
            .Select(t => ToTown(t, byKey.GetValueOrDefault(t.Key)))
            .OrderBy(t => t.FirstOn).ThenBy(t => t.Id)
            .Select(t => t with { InkIndex = (stamped[t.Kind] = stamped.GetValueOrDefault(t.Kind, -1) + 1) })
            .Reverse()];
    }

    /// <summary>The badges, oldest first.</summary>
    /// <param name="chargeAway">When and where the first charge away from home was, or null when there has been none.</param>
    /// <param name="towns">The towns as <see cref="Towns"/> gives them, so a badge counts the visits the page shows.</param>
    public IReadOnlyList<WorldFeat> Feats((DateTime At, double Latitude, double Longitude)? chargeAway, IReadOnlyList<WorldTown> towns) =>
        [.. AreaFeats()
            .Concat(DistanceFeats("km", 1))
            .Concat(DistanceFeats("mi", KmPerMile))
            .Concat(TownFeats(towns))
            .Concat(FirstFeats())
            .Append(chargeAway is not { } charge ? null : new WorldFeat(
                WorldFeatKind.ChargeAway, null, null, DayOf(charge.At), null, null, NameOf(_atlas.Find(charge.Latitude, charge.Longitude))))
            .OfType<WorldFeat>()
            .OrderBy(f => f.EarnedOn is not null).ThenBy(f => f.EarnedOn).ThenBy(f => f.Kind).ThenBy(f => f.Value)];

    /// <summary>What a trip added; null for a trip that does not count.</summary>
    public WorldTripNews? NewsOf(long tripId, IReadOnlyList<WorldTown> towns, IReadOnlyList<WorldFeat> feats)
    {
        if (_drives.FirstOrDefault(d => d.Trip.Id == tripId) is not { } drive) return null;
        // The first trip there ever was starts somewhere: that is where the car lives, not news.
        var newTowns = _towns.Values.Where(t => t.FirstTripId == tripId && !(t.IsHome && drive == _drives[0])).Select(t => t.AreaId).ToHashSet();
        return new WorldTripNews(
            _areas.Values.Count(a => a.FirstTripId == tripId),
            // As this trip knew them: a town it only drove through may have been visited since.
            [.. towns.Where(t => newTowns.Contains(t.Id))
                .Select(t => drive.EndArea is { IsTown: true } end && _towns[end.TownKey].AreaId == t.Id
                    ? t
                    : t with { Kind = TownVisitKind.Passage, Visits = 0, FirstOn = DayOf(drive.Trip.StartedAt) })
                .OrderBy(t => t.Kind == TownVisitKind.Passage)],
            [.. feats.Where(f => f.TripId == tripId)],
            Unknown(tripId).Any());
    }

    /// <summary>
    /// The trips worth a stamp in the album without anyone starring them, and why: the first reason
    /// of <see cref="StampReason"/> that goes for them. The badges come with the ones that have no other.
    /// </summary>
    /// <param name="towns">The towns as <see cref="Towns"/> gives them, so a passage the driver corrected is no visit.</param>
    public IReadOnlyDictionary<long, (StampReason Reason, IReadOnlyList<WorldFeat> Badges)> Memorable(IReadOnlyList<WorldTown> towns)
    {
        var visited = towns.Where(t => t.Kind == TownVisitKind.Visit).Select(t => t.Id).ToHashSet();
        var firstVisits = _towns.Values
            .Where(t => !t.IsHome && visited.Contains(t.AreaId))
            // Called a visit by the driver, the first stop there will do, however short.
            .Select(t => (t.Stays.FirstOrDefault(s => s.IsVisit) ?? t.Stays.FirstOrDefault())?.TripId)
            .OfType<long>().ToHashSet();
        var badges = Feats(null, towns).Where(f => f.TripId is not null)
            .ToLookup(f => f.TripId!.Value);

        var memorable = new Dictionary<long, (StampReason, IReadOnlyList<WorldFeat>)>();
        var last = new Dictionary<StampReason, DateTime>();
        var farthest = 0.0;
        foreach (var drive in _drives)
        {
            var (id, at, km) = (drive.Trip.Id, drive.Trip.StartedAt, DistanceKm(drive.Trip));
            // Each is asked of every trip, whatever it is in the album for: the next one counts from it.
            var (coast, border, mountain) = (
                IsRare(StampReason.Coast, ReachedCoast(drive)),
                IsRare(StampReason.Border, drive.Regions.Count > 1),
                IsRare(StampReason.Mountain, IsMountainous(drive)));
            var longest = km >= LongTripKm && km > farthest;
            farthest = Math.Max(farthest, km);

            StampReason? reason =
                firstVisits.Contains(id) ? StampReason.FirstVisit
                : drive.IsReunion ? StampReason.Reunion
                : coast ? StampReason.Coast
                : border ? StampReason.Border
                : mountain ? StampReason.Mountain
                : longest ? StampReason.Longest
                : null;
            if (reason is { } why) memorable[id] = (why, []);
            else if (badges.Contains(id)) memorable[id] = (StampReason.Badge, [.. badges[id]]);

            bool IsRare(StampReason what, bool did)
            {
                if (!did) return false;
                var isRare = !last.TryGetValue(what, out var before) || at - before >= RareAfter;
                last[what] = at;
                return isRare;
            }
        }
        return memorable;
    }

    /// <summary>The scene a trip earned: the rarest of what it did.</summary>
    public StampStyle StyleOf(long tripId) =>
        _drives.FirstOrDefault(d => d.Trip.Id == tripId) is { } drive ? StylesOf(drive).FirstOrDefault(StampStyle.Classic) : StampStyle.Classic;

    /// <summary>The scenes any trip so far has earned, and the one every stamp may have.</summary>
    public IReadOnlyList<StampStyle> Styles() =>
        [.. _drives.SelectMany(StylesOf).Append(StampStyle.Classic).Distinct().Order()];

    /// <summary>The town a trip ended in, with the code for its postmark.</summary>
    public (string? Name, string? Code) DestinationOf(long tripId) =>
        _drives.FirstOrDefault(d => d.Trip.Id == tripId)?.EndArea is { IsTown: true } area
            ? (area.Name, area.RegionCode is { } code && code.All(char.IsAsciiLetter) ? code : area.CountryCode)
            : (null, null);

    /// <summary>
    /// Where the car stops most, for a car whose driver saved no home: the middle of the hexagon the
    /// most trips ended in. Null without trips.
    /// </summary>
    public (double Latitude, double Longitude)? UsualStop() =>
        _drives.Count == 0 ? null : _grid.CentreOf(_drives
            .GroupBy(d => _grid.CellOf(d.Trip.EndLatitude, d.Trip.EndLongitude))
            .MaxBy(g => g.Count())!.Key);

    private DateOnly DayOf(DateTime utc) => ZoneTime.DateOf(utc, _zone);

    private void Explore(Drive drive)
    {
        var day = DayOf(drive.Trip.StartedAt);
        foreach (var cell in drive.Cells)
        {
            if (!_areas.TryGetValue(cell, out var area))
                _areas[cell] = area = new AreaState(day, drive.Trip.Id);
            if (area.LastOn != day)
            {
                area.LastOn = day;
                area.Days++;
            }
        }

        if (drive.StartArea is { IsTown: true } start) Be(start, day, drive);
        foreach (var passed in drive.CellAreas.OfType<TownArea>().Where(a => a.IsTown).GroupBy(a => a.TownKey))
            if (passed.Count() >= PassageAreas) Be(passed.First(), day, drive);
        if (drive.EndArea is { IsTown: true } end) Be(end, DayOf(drive.Trip.EndedAt), drive);

        for (var i = 0; i < drive.Cells.Length; i++)
            if (drive.CellAreas[i] is { IsTown: true } town && _towns.TryGetValue(town.TownKey, out var state)) state.Cells.Add(drive.Cells[i]);
    }

    private void Be(TownArea area, DateOnly day, Drive drive)
    {
        if (!_towns.TryGetValue(area.TownKey, out var town))
        {
            var known = _atlas.Town(area.TownKey) ?? area;
            _towns[area.TownKey] = town = new TownState(area.TownKey, known, drive.Trip.Id)
            {
                IsHome = drive == _drives[0] && area.TownKey == drive.StartArea?.TownKey,
            };
            _regions.TryAdd(RegionKey(known), _regions.Count);
        }
        town.Days.Add(day);
        town.TripIds.Add(drive.Trip.Id);
        if (RegionKey(town.Area) is var region && !drive.Regions.Contains(region)) drive.Regions.Add(region);
    }

    // A stay runs from arriving in a town until leaving for another one; drives inside the town do
    // not end it. So a day of short stops in one town is one long visit, not seven brief ones.
    private void FollowStays()
    {
        Stay? stay = null;
        for (var i = 0; i < _drives.Count; i++)
        {
            var drive = _drives[i];
            var until = i + 1 < _drives.Count ? _drives[i + 1].Trip.StartedAt : _now;
            var left = _departures.FirstOrDefault(d => d >= drive.Trip.EndedAt, until);
            if (left < until) until = left;
            // Where the car stood before the first trip: at home, for all anyone knows for years.
            if (i == 0 && drive.StartArea is { IsTown: true } home)
                stay = AddStay(home.TownKey, drive.Trip.StartedAt, drive.Trip.StartedAt, tripId: null, isHome: true);

            var end = drive.EndArea is { IsTown: true } area ? area.TownKey : null;
            if (stay is not null && end == stay.Town && drive.StartArea?.TownKey == stay.Town)
                stay.Until = until;
            else
                stay = end is null ? null : AddStay(end, drive.Trip.EndedAt, until, drive.Trip.Id, isHome: false);
        }

        foreach (var town in _towns.Values)
        {
            foreach (var visit in town.Stays.Where(s => s.IsVisit))
            {
                for (var day = DayOf(visit.From); day <= DayOf(visit.Until); day = day.AddDays(1)) town.Days.Add(day);
            }
        }
    }

    private Stay AddStay(string town, DateTime from, DateTime until, long? tripId, bool isHome)
    {
        var stay = new Stay(town, from, tripId, isHome) { Until = until };
        _towns[town].Stays.Add(stay);
        return stay;
    }

    private void MarkDebuts()
    {
        var debuts = _towns.Values
            .Select(t => t.Stays.FirstOrDefault(s => s.IsVisit))
            .OfType<Stay>()
            .Where(s => !s.IsHome && s.TripId is not null)
            .GroupBy(s => DayOf(s.From).Year)
            .Select(year => year.MinBy(s => s.From)!.TripId!.Value)
            .ToHashSet();
        foreach (var drive in _drives.Where(d => debuts.Contains(d.Trip.Id))) drive.IsDebut = true;
    }

    // After the stays are known, so a car that stood in its own town all winter was never away from it.
    private void MarkReunions()
    {
        foreach (var drive in _drives)
        {
            if (drive.EndArea is not { IsTown: true } end || end.TownKey == drive.StartArea?.TownKey) continue;
            var left = DayOf(drive.Trip.StartedAt);
            var before = _towns[end.TownKey].Days.GetViewBetween(DateOnly.MinValue, left.AddDays(-1));
            drive.IsReunion = before.Count > 0 && left.DayNumber - before.Max.DayNumber >= ReunionDays;
        }
    }

    private IEnumerable<StampStyle> StylesOf(Drive drive)
    {
        if (drive.IsReunion) yield return StampStyle.Reunion;
        if (drive.IsDebut) yield return StampStyle.Debut;
        if (ReachedCoast(drive)) yield return StampStyle.Coast;
        if (IsMountainous(drive)) yield return StampStyle.Mountain;
        if (drive.Trace?.DarkShare > NightShare) yield return StampStyle.Night;
        if (drive.Regions.Count > 1) yield return StampStyle.Border;
    }

    private static bool IsMountainous(Drive drive) =>
        drive.Trace is { LowestM: { } low, HighestM: { } high } && high - low >= MountainM;

    // To a town by the sea from somewhere else: a car that lives by the sea has not reached it by
    // driving round the block, or by coming home.
    private bool ReachedCoast(Drive drive) =>
        drive.EndArea is { IsTown: true } end && end.TownKey != drive.StartArea?.TownKey
        && !_towns[end.TownKey].IsHome && _atlas.IsCoastal(end.TownKey);

    private WorldTown ToTown(TownState town, TownMark? mark)
    {
        var visits = town.Stays.Where(s => s.IsVisit).ToList();
        var kind = mark?.Kind ?? (visits.Count > 0 ? TownVisitKind.Visit : TownVisitKind.Passage);
        var first = kind == TownVisitKind.Visit && visits.Count > 0 ? DayOf(visits[0].From) : town.Days.Min;
        return new WorldTown(
            town.AreaId, town.Area.Name, town.Area.Region, town.Area.RegionCode, town.Area.CountryCode,
            InkIndex: 0,
            kind, mark?.Kind is not null,
            first, town.Days.Max,
            kind == TownVisitKind.Visit ? Math.Max(1, visits.Select(v => DayOf(v.From)).Distinct().Count()) : 0,
            town.Days.Count, town.Cells.Count,
            _atlas.Outline(town.Key), mark?.Note, mark?.PhotoId,
            [.. _drives.Where(d => town.TripIds.Contains(d.Trip.Id)).Reverse().Take(TripsPerTown)
                .Select(d => new WorldTownTrip(d.Trip.Id, d.Trip.StartedAt, DistanceKm(d.Trip)))]);
    }

    private IEnumerable<WorldFeat> AreaFeats()
    {
        var perTrip = _areas.Values.CountBy(a => a.FirstTripId).ToDictionary();
        return Steps(AreaSteps, ownPictures: 3, _drives, d => perTrip.GetValueOrDefault(d.Trip.Id))
            .Select(s => new WorldFeat(WorldFeatKind.Areas, s.Step, null, DayOf(s.At.Trip.StartedAt), s.At.Trip.Id, s.At.Trip.StartedAt, null));
    }

    private IEnumerable<WorldFeat> TownFeats(IReadOnlyList<WorldTown> towns)
    {
        // By the day each was first visited: the driver may have said a passage was a visit, so no trip is named.
        var visited = towns.Where(t => t.Kind == TownVisitKind.Visit).OrderBy(t => t.FirstOn).ToList();
        return Steps(TownSteps, ownPictures: 1, visited, _ => 1)
            .Select(s => new WorldFeat(WorldFeatKind.Towns, s.Step, null, s.At.FirstOn, null, null, s.At.Name));
    }

    // The odometer knows what the car drove before GarageStack did: a step it had passed by the
    // first trip counts too, without a day.
    private IEnumerable<WorldFeat> DistanceFeats(string unit, double kmPerUnit)
    {
        var start = _drives.Select(d => d.Trip.OdometerStartKm ?? d.Trip.OdometerEndKm).FirstOrDefault(km => km is not null) / kmPerUnit;
        var feats = new List<WorldFeat>();
        foreach (var step in DistanceSteps)
        {
            if (start is null) break;
            if (start >= step)
            {
                feats.Add(new(WorldFeatKind.Distance, step, unit, null, null, null, null));
                continue;
            }
            if (_drives.FirstOrDefault(d => d.Trip.OdometerEndKm / kmPerUnit >= step) is not { } drive) break;
            feats.Add(new(WorldFeatKind.Distance, step, unit, DayOf(drive.Trip.EndedAt), drive.Trip.Id, drive.Trip.StartedAt, null));
        }
        foreach (var feat in TopSteps(feats, ownPictures: 3)) yield return feat;

        if (_drives.FirstOrDefault(d => DistanceKm(d.Trip) >= 100 * kmPerUnit) is { } far)
            yield return new(WorldFeatKind.LongTrip, 100, unit, DayOf(far.Trip.StartedAt), far.Trip.Id, far.Trip.StartedAt, NameOf(far.EndArea));
    }

    private IEnumerable<WorldFeat?> FirstFeats()
    {
        yield return HighestFeat();

        if (_drives.FirstOrDefault(ReachedCoast) is { } coast)
            yield return new(WorldFeatKind.Coast, null, null, DayOf(coast.Trip.EndedAt), coast.Trip.Id, coast.Trip.StartedAt, NameOf(coast.EndArea));

        var homeRegion = _regions.Count > 0 ? _regions.MinBy(r => r.Value).Key : null;
        if (_drives.FirstOrDefault(d => d.Regions.Any(r => r != homeRegion)) is { } abroad)
        {
            var region = abroad.Regions.First(r => r != homeRegion);
            var there = _towns.Values.First(t => RegionKey(t.Area) == region).Area;
            yield return new(WorldFeatKind.Region, null, null, DayOf(abroad.Trip.EndedAt), abroad.Trip.Id, abroad.Trip.StartedAt, there.Region ?? there.Name);
        }
    }

    private WorldFeat? HighestFeat()
    {
        var measured = _drives.Where(d => d.Trace?.HighestM is not null).ToList();
        if (measured.Count == 0) return null;
        // The height the car lives at: the middle one of how low each trip came, which a holiday in
        // the mountains does not move.
        var home = measured.Select(d => d.Trace!.LowestM!.Value).Order().ElementAt(measured.Count / 2);
        var top = measured.MaxBy(d => d.Trace!.HighestM)!;
        return top.Trace!.HighestM - home < HighAboveHomeM
            ? null
            : new(WorldFeatKind.Highest, Math.Round(top.Trace.HighestM!.Value), null, DayOf(top.Trip.StartedAt), top.Trip.Id, top.Trip.StartedAt, NameOf(top.EndArea));
    }

    private static string? NameOf(TownArea? area) => area is { IsTown: true } ? area.Name : null;

    // Which item, counted up in order, reached each step.
    private static IEnumerable<(int Step, T At)> Steps<T>(int[] steps, int ownPictures, IEnumerable<T> items, Func<T, int> count)
    {
        var (reached, total) = (new List<(int, T)>(), 0);
        foreach (var item in items)
        {
            total += count(item);
            while (reached.Count < steps.Length && total >= steps[reached.Count]) reached.Add((steps[reached.Count], item));
        }
        return TopSteps(reached, ownPictures);
    }

    // The steps past the ones with a picture of their own share the last picture: only the highest is shown.
    private static IEnumerable<T> TopSteps<T>(List<T> reached, int ownPictures) =>
        reached.Take(ownPictures - 1).Concat(reached.Skip(ownPictures - 1).TakeLast(1));

    private static string RegionKey(TownArea area) => $"{area.CountryCode}|{area.RegionCode ?? area.Region}";

    private sealed class Drive(
        TripLogEntry trip, TripTrace? trace, HexCell[] cells, TownArea?[] cellAreas, TownArea? startArea, TownArea? endArea)
    {
        public TripLogEntry Trip { get; } = trip;
        public TripTrace? Trace { get; } = trace;
        public HexCell[] Cells { get; } = cells;
        public TownArea?[] CellAreas { get; } = cellAreas;
        public TownArea? StartArea { get; } = startArea;
        public TownArea? EndArea { get; } = endArea;

        /// <summary>The regions it was in, in the order it came to them.</summary>
        public List<string> Regions { get; } = [];
        public bool IsReunion { get; set; }
        public bool IsDebut { get; set; }
    }

    private sealed class AreaState(DateOnly firstOn, long firstTripId)
    {
        public DateOnly FirstOn { get; } = firstOn;
        public long FirstTripId { get; } = firstTripId;
        public DateOnly? LastOn { get; set; }
        public int Days { get; set; }
    }

    private sealed class TownState(string key, TownArea area, long firstTripId)
    {
        public string Key { get; } = key;
        public TownArea Area { get; } = area;
        public int AreaId => Area.Id;
        public long FirstTripId { get; } = firstTripId;

        /// <summary>The town the car's first trip started in. No town is, for a trip that started outside any.</summary>
        public bool IsHome { get; init; }
        public SortedSet<DateOnly> Days { get; } = [];
        public HashSet<long> TripIds { get; } = [];
        public HashSet<HexCell> Cells { get; } = [];
        public List<Stay> Stays { get; } = [];
    }

    private sealed class Stay(string town, DateTime from, long? tripId, bool isHome)
    {
        public string Town { get; } = town;
        public DateTime From { get; } = from;
        public DateTime Until { get; set; }
        public long? TripId { get; } = tripId;
        public bool IsHome { get; } = isHome;
        public bool IsVisit => IsHome || Until - From >= WorldLimits.VisitAtLeast;
    }
}
