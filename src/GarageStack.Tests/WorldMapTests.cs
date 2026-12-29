using System.Text.Json;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

/// <summary>What trips make of My world, on a map of three square towns in a row, two regions and a coast.</summary>
public class WorldMapTests
{
    private static readonly DateTime T0 = new(2026, 3, 2, 8, 0, 0, DateTimeKind.Utc);
    private static readonly HexGrid Grid = new(50);

    // Home from 5.0 to 5.1 east, Midway to 5.2, Seaside to 5.3 in another region and by the sea.
    private static readonly TownArea[] Areas =
    [
        Town(1, "Home", "NH", 5.0), Town(2, "Midway", "NH", 5.1), Town(3, "Seaside", "ZH", 5.2, coastal: true),
    ];

    private static readonly (double, double) Home = (52.05, 5.05);
    private static readonly (double, double) Midway = (52.05, 5.15);
    private static readonly (double, double) Seaside = (52.05, 5.25);

    private static TownArea Town(int id, string name, string region, double west, bool? coastal = false) => new()
    {
        Id = id,
        Name = name,
        Region = region,
        RegionCode = region,
        CountryCode = "NL",
        TownKey = TownArea.KeyOf(name, region, region, "NL"),
        MinLatitude = 52,
        MaxLatitude = 52.1,
        MinLongitude = west,
        MaxLongitude = west + 0.1,
        OutlineJson = JsonSerializer.Serialize(new[] { new[] { new[] { 52, west }, [52.1, west], [52.1, west + 0.1], [52, west + 0.1], [52, west] } }),
        IsCoastal = coastal,
    };

    private sealed class Log
    {
        private readonly List<TripLogEntry> _trips = [];
        public Dictionary<long, TripTrace> Traces { get; } = [];
        public IReadOnlyList<TripLogEntry> Trips => _trips;

        public Log Drive(
            double atHours, (double Lat, double Lon) from, (double Lat, double Lon) to, double hours = 0.5,
            double? odometer = null, double? odometerEnd = null, double[]? heights = null)
        {
            var (start, id) = (T0.AddHours(atHours), _trips.Count + 1L);
            var points = Enumerable.Range(0, 21).Select(i => new TripPoint(
                start.AddHours(hours * i / 20), from.Lat + (to.Lat - from.Lat) * i / 20, from.Lon + (to.Lon - from.Lon) * i / 20, 50)).ToList();
            var trip = new TripLogEntry(
                id, start, start.AddHours(hours), 14, from.Lat, from.Lon, to.Lat, to.Lon, odometer, odometerEnd, null, null, null, null);
            _trips.Add(trip);
            Traces[id] = TripTraces.Build(1, trip, Grid, points,
                [.. (heights ?? []).Select((m, i) => new ElevationReading(start.AddMinutes(i), m))]);
            return this;
        }

        public WorldMap Map(double nowHours = 24 * 400, params TownArea[] areas) => new(
            _trips, Traces, new TownAtlas(areas.Length == 0 ? Areas : areas), Grid, TimeZoneInfo.Utc, T0.AddHours(nowHours));
    }

    private static WorldTown Of(WorldMap map, string name, params TownMark[] marks) => map.Towns(marks).Single(t => t.Name == name);

    [Fact]
    public void ATownDrivenThrough_IsAPassage_AndTheOneStayedInAVisit()
    {
        var map = new Log().Drive(0, Home, Seaside).Drive(6, Seaside, Home).Map();

        Assert.Equal(TownVisitKind.Passage, Of(map, "Midway").Kind);
        Assert.Equal(0, Of(map, "Midway").Visits);
        var seaside = Of(map, "Seaside");
        Assert.Equal((TownVisitKind.Visit, 1, 1), (seaside.Kind, seaside.Visits, seaside.Days));
        Assert.Equal(2, seaside.Trips.Count);
    }

    [Fact]
    public void AStampsInks_GoByWhichOfItsKindTheTownWas_FromTheFirstOn()
    {
        var map = new Log().Drive(0, Home, Seaside).Drive(6, Seaside, Home).Drive(24, Home, Midway).Drive(30, Midway, Home).Map();

        var towns = map.Towns([]);
        foreach (var kind in towns.GroupBy(t => t.Kind))
        {
            Assert.Equal(Enumerable.Range(0, kind.Count()), kind.OrderBy(t => t.FirstOn).ThenBy(t => t.Id).Select(t => t.InkIndex));
        }
        Assert.True(towns.Count(t => t.Kind == TownVisitKind.Visit) > 1);
    }

    [Fact]
    public void AShortStop_IsAPassage_ButADayOfShortStopsInOneTown_IsAVisit()
    {
        // Twenty minutes at a charger.
        var charge = new Log().Drive(0, Home, Midway).Drive(0.85, Midway, Seaside).Drive(9, Seaside, Home).Map();
        Assert.Equal(TownVisitKind.Passage, Of(charge, "Midway").Kind);

        // Three stops of twenty minutes, never leaving town.
        var errands = new Log().Drive(0, Home, Midway, 0.2).Drive(0.5, Midway, (52.06, 5.16), 0.1).Drive(0.95, (52.06, 5.16), Midway, 0.1)
            .Drive(1.4, Midway, Home, 0.2).Map();
        Assert.Equal((TownVisitKind.Visit, 1), (Of(errands, "Midway").Kind, Of(errands, "Midway").Visits));
    }

    [Fact]
    public void ComingBack_CountsAnotherVisit_AndKeepsTheFirstDate()
    {
        var map = new Log().Drive(0, Home, Seaside).Drive(5, Seaside, Home).Drive(24 * 7, Home, Seaside).Drive(24 * 7 + 30, Seaside, Home).Map();

        var seaside = Of(map, "Seaside");
        Assert.Equal(2, seaside.Visits);
        Assert.Equal(new DateOnly(2026, 3, 2), seaside.FirstOn);
        // It slept there the second time: the 9th and the 10th, besides the 2nd.
        Assert.Equal((3, new DateOnly(2026, 3, 10)), (seaside.Days, seaside.LastOn));
    }

    [Fact]
    public void WhatTheDriverSaysOfATown_Counts()
    {
        var map = new Log().Drive(0, Home, Seaside).Drive(6, Seaside, Home).Map();
        TownMark Mark(string key, TownVisitKind kind) => new() { TownKey = key, Kind = kind, Note = "Lunch" };

        var midway = Of(map, "Midway", Mark("NL|NH|Midway", TownVisitKind.Visit));
        Assert.Equal((TownVisitKind.Visit, true, 1, "Lunch"), (midway.Kind, midway.KindIsManual, midway.Visits, midway.Note));
        Assert.Equal(TownVisitKind.Passage, Of(map, "Seaside", Mark("NL|ZH|Seaside", TownVisitKind.Passage)).Kind);
    }

    [Fact]
    public void AnArea_KnowsWhenItWasFirstReached_AndOnHowManyDays()
    {
        var map = new Log().Drive(0, Home, Midway).Drive(3, Midway, Home).Drive(24, Home, Midway).Map();

        var home = map.Areas().Single(a => new HexCell(a.Q, a.R) == Grid.CellOf(Home.Item1, Home.Item2));
        Assert.Equal((new DateOnly(2026, 3, 2), 2), (home.FirstOn, home.Days));
    }

    [Fact]
    public void ATripsNews_IsWhatNoTripBeforeItReached()
    {
        var map = new Log().Drive(0, Home, Midway).Drive(3, Midway, Home).Drive(24, Home, Seaside).Drive(30, Seaside, Home).Map();
        var towns = map.Towns([]);
        var feats = map.Feats(null, towns);

        var news = map.NewsOf(3, towns, feats)!;
        Assert.True(news.NewAreas > 0);
        Assert.Equal(["Seaside"], news.NewTowns.Select(t => t.Name));
        Assert.Equal([WorldFeatKind.Coast, WorldFeatKind.Region], news.Feats.Select(f => f.Kind).Order());
        Assert.Equal(0, map.NewsOf(4, towns, feats)!.NewAreas);
        // Seen first in passing, visited later: news of the passing only.
        var twice = new Log().Drive(0, Home, Seaside).Drive(6, Seaside, Midway).Drive(20, Midway, Home).Map();
        var first = twice.NewsOf(1, twice.Towns([]), [])!.NewTowns;
        Assert.Equal([("Seaside", TownVisitKind.Visit), ("Midway", TownVisitKind.Passage)], first.Select(t => (t.Name, t.Kind)));
        // Where the car lives is no news.
        Assert.Equal(["Midway"], map.NewsOf(1, towns, feats)!.NewTowns.Select(t => t.Name));
        Assert.Null(map.NewsOf(99, towns, feats));
    }

    [Fact]
    public void DrivingRoundTheBlockInATownByTheSea_IsNoTripToTheCoast()
    {
        var map = new Log().Drive(0, Seaside, (52.06, 5.26)).Drive(3, (52.06, 5.26), Seaside).Map();

        Assert.DoesNotContain(map.Feats(null, map.Towns([])), f => f.Kind == WorldFeatKind.Coast);
        Assert.Equal([StampStyle.Classic], map.Styles());
    }

    [Fact]
    public void TheHighestPoint_IsMeasuredFromWhereTheCarLives()
    {
        // A city at 760 m: 900 m is a hill there, 1,600 m a mountain.
        double[] city = [760, 770, 765, 760], hill = [760, 880, 900, 890, 760], mountain = [760, 760, 1200, 1610, 1600, 1590];

        var hills = new Log().Drive(0, Home, Midway, heights: city).Drive(3, Midway, Home, heights: hill).Map();
        Assert.DoesNotContain(hills.Feats(null, []), f => f.Kind == WorldFeatKind.Highest);

        var log = new Log().Drive(0, Home, Midway, heights: city).Drive(3, Midway, Home, heights: city).Drive(24, Home, Midway, heights: mountain);
        Assert.Equal(1600, log.Map().Feats(null, []).Single(f => f.Kind == WorldFeatKind.Highest).Value);
        Assert.Equal(StampStyle.Mountain, log.Map(areas: [Areas[0]]).StyleOf(3));
    }

    [Fact]
    public void ASingleWildHeight_IsLeftOut()
    {
        var map = new Log().Drive(0, Home, Midway, heights: [5, 6, 2400, 5, 6, 5]).Map();

        Assert.DoesNotContain(map.Feats(null, []), f => f.Kind == WorldFeatKind.Highest);
    }

    [Fact]
    public void TheOdometer_CountsInKilometresAndInMiles_AndWhatItReadBeforeHasNoDay()
    {
        var map = new Log().Drive(0, Home, Midway, odometer: 1_590, odometerEnd: 1_605).Drive(3, Midway, Home, odometer: 1_605, odometerEnd: 1_620).Map();
        var feats = map.Feats(null, []).Where(f => f.Kind == WorldFeatKind.Distance).ToList();

        // 1,000 km was before GarageStack; 1,000 miles are 1,609 km.
        Assert.Equal([("km", null), ("mi", 2L)], feats.Select(f => (f.Unit, f.TripId)));
    }

    [Fact]
    public void PastTheLastPicture_OnlyTheHighestStepIsShown()
    {
        var map = new Log().Drive(0, Home, Midway, odometer: 123_000, odometerEnd: 123_015).Map();

        Assert.Equal([1_000, 5_000, 100_000], map.Feats(null, []).Where(f => f is { Kind: WorldFeatKind.Distance, Unit: "km" }).Select(f => f.Value!.Value));
    }

    [Fact]
    public void TheFirstLongTrip_GoesByTheOdometer()
    {
        var map = new Log().Drive(0, Home, Midway, odometer: 0, odometerEnd: 99).Drive(3, Midway, Seaside, odometer: 99, odometerEnd: 230).Map();
        var far = map.Feats(null, []).Where(f => f.Kind == WorldFeatKind.LongTrip).ToList();

        Assert.Equal([("km", 2L), ("mi", null)], new[] { far.SingleOrDefault(f => f.Unit == "km"), far.SingleOrDefault(f => f.Unit == "mi") }
            .Select((f, i) => (i == 0 ? "km" : "mi", f?.TripId)));
        Assert.Equal("Seaside", far[0].Town);
    }

    [Fact]
    public void AStyle_IsTheRarestOfWhatATripDid()
    {
        var map = new Log()
            .Drive(0, Home, Midway).Drive(3, Midway, Home)
            // The second new town of the year, by the sea.
            .Drive(24, Home, Seaside).Drive(30, Seaside, Home)
            // Back after seven months.
            .Drive(24 * 220, Home, Seaside).Drive(24 * 220 + 5, Seaside, Home).Map();

        Assert.Equal(
            [StampStyle.Debut, StampStyle.Classic, StampStyle.Coast, StampStyle.Border, StampStyle.Reunion],
            new long[] { 1, 2, 3, 4, 5 }.Select(map.StyleOf));
        Assert.Contains(StampStyle.Classic, map.Styles());
    }

    private static (long, StampReason)[] Album(WorldMap map, params TownMark[] marks) =>
        [.. map.Memorable(map.Towns(marks)).OrderBy(m => m.Key).Select(m => (m.Key, m.Value.Reason))];

    [Fact]
    public void TheAlbum_HasTheTripsWorthRemembering()
    {
        var log = new Log()
            // A first visit, and the way home.
            .Drive(0, Home, Midway).Drive(3, Midway, Home)
            // The first visit to the sea and home again over the border; the week after is nothing new.
            .Drive(24, Home, Seaside).Drive(30, Seaside, Home)
            .Drive(24 * 8, Home, Seaside).Drive(24 * 8 + 6, Seaside, Home)
            // A summer later the sea is worth it again, and after a winter it is a reunion.
            .Drive(24 * 60, Home, Seaside).Drive(24 * 60 + 5, Seaside, Home)
            .Drive(24 * 300, Home, Seaside).Drive(24 * 300 + 5, Seaside, Home);
        var map = log.Map();

        Assert.Equal(
            [(1, StampReason.FirstVisit), (3, StampReason.FirstVisit), (7, StampReason.Coast), (9, StampReason.Reunion)],
            Album(map));
        // Told it only passed through Midway, the first trip there is nothing special.
        Assert.DoesNotContain((1, StampReason.FirstVisit), Album(map, new TownMark { TownKey = TownArea.KeyOf("Midway", "NH", "NH", "NL"), Kind = TownVisitKind.Passage }));
    }

    [Fact]
    public void TheAlbum_IsNotFloodedByWhatTheCarDoesAllTheTime()
    {
        double[] hill = [10, 10, 10, 900, 900, 900];
        var log = new Log();
        // Three weeks of a long commute over a mountain, a little further on the last day.
        for (var day = 0; day < 21; day++)
        {
            var km = 120 * day;
            log.Drive(24 * day, Home, (52.06, 5.06), odometer: 20_000 + km, odometerEnd: 20_000 + km + (day == 20 ? 125 : 120), heights: hill);
        }

        var album = Album(log.Map());
        Assert.Equal((1, StampReason.Mountain), album[0]);
        Assert.Equal((21, StampReason.Longest), album[^1]);
        Assert.Equal(2, album.Length);
    }

    [Fact]
    public void ACarThatLivesByTheSea_DoesNotReachItByComingHome()
    {
        var map = new Log().Drive(0, Seaside, Home).Drive(6, Home, Seaside).Map();

        Assert.DoesNotContain(map.Feats(null, map.Towns([])), f => f.Kind == WorldFeatKind.Coast);
        Assert.Equal([(1, StampReason.FirstVisit)], Album(map));
    }

    [Fact]
    public void ACarThatStartsOutsideAnyTown_HasNoHomeTown_AndTheFirstOneItGoesToIsNews()
    {
        var map = new Log().Drive(0, (52.05, 4.9), Seaside).Drive(6, Seaside, (52.05, 4.9)).Map();

        Assert.Equal([(1, StampReason.FirstVisit)], Album(map));
        Assert.Equal(1, Assert.Single(map.Feats(null, map.Towns([])), f => f.Kind == WorldFeatKind.Coast).TripId);
    }

    [Fact]
    public void AShortStopTheDriverCallsAVisit_IsAFirstVisit()
    {
        var map = new Log().Drive(0, Home, Midway).Drive(0.85, Midway, Home).Map();

        Assert.Empty(Album(map));
        Assert.Equal([(1, StampReason.FirstVisit)], Album(map, new TownMark { TownKey = TownArea.KeyOf("Midway", "NH", "NH", "NL"), Kind = TownVisitKind.Visit }));
    }

    [Fact]
    public void ABadge_IsAReasonOnlyWithoutAnother()
    {
        var map = new Log().Drive(0, Home, Midway, odometer: 990, odometerEnd: 1_005).Drive(3, Midway, Home, odometer: 4_990, odometerEnd: 5_005).Map();
        var album = map.Memorable(map.Towns([]));

        Assert.Equal((StampReason.FirstVisit, 0), (album[1].Reason, album[1].Badges.Count));
        Assert.Equal(StampReason.Badge, album[2].Reason);
        Assert.Equal([(1_000, "mi"), (5_000, "km")], album[2].Badges.Select(b => (b.Value!.Value, b.Unit!)));
    }

    [Fact]
    public void WhatIsNotKnownYet_IsAskedAboutWhereTheCarStoppedFirst()
    {
        var log = new Log().Drive(0, Home, Midway).Drive(3, Midway, Seaside);
        var map = log.Map(areas: [Areas[0]]);

        Assert.Equal([(52.05, 5.25, true), (52.05, 5.15, true)], map.Unknown().Take(2));
        Assert.DoesNotContain(log.Map().Unknown(), _ => true);
        // Only the trip asked about.
        Assert.Equal((52.05, 5.15, true), map.Unknown(1).First());
        Assert.Equal(["Seaside"], log.Map(areas: [Areas[0], Areas[1], Town(3, "Seaside", "ZH", 5.2, coastal: null)]).CoastUnknown().Select(a => a.Name));
    }

    [Fact]
    public void ATripNobodySaw_ExploresOnlyItsTwoEnds()
    {
        var trip = new Log().Drive(0, Home, Seaside).Trips[0] with { IsUnseen = true };

        Assert.Equal(2, TripTraces.Build(1, trip, Grid, [new(T0, 52.05, 5.05, null), new(T0, 52.05, 5.25, null)], []).Cells.Length);
    }

    [Fact]
    public void AStamp_ChangesWithTheTrip()
    {
        var trip = new Log().Drive(0, Home, Seaside).Trips[0];

        Assert.Equal(TripTraces.StampOf(trip, Grid), TripTraces.StampOf(trip with { Notes = "Fun" }, Grid));
        Assert.NotEqual(TripTraces.StampOf(trip, Grid), TripTraces.StampOf(trip with { DistanceKm = 15 }, Grid));
        Assert.NotEqual(TripTraces.StampOf(trip, Grid), TripTraces.StampOf(trip, new HexGrid(40)));
    }

    [Fact]
    public void AHiddenTrip_EndsTheStayBeforeIt()
    {
        // Five minutes in Midway, off again on a trip that is hidden, and next seen in Seaside a day later.
        var log = new Log().Drive(0, Home, Midway).Drive(24, Seaside, (52.06, 5.26));
        WorldMap Map(params DateTime[] departures) => new(
            log.Trips, log.Traces, new TownAtlas(Areas), Grid, TimeZoneInfo.Utc, T0.AddDays(3), departures);

        Assert.Equal(TownVisitKind.Visit, Of(Map(), "Midway").Kind);
        Assert.Equal((TownVisitKind.Passage, 1), (Of(Map(T0.AddMinutes(35)), "Midway").Kind, Of(Map(T0.AddMinutes(35)), "Midway").Days));
    }

    [Fact]
    public void ACarThatStoodInItsOwnTownAllWinter_WasNeverAway()
    {
        var map = new Log().Drive(0, Midway, Home).Drive(24 * 220, Home, (52.06, 5.06)).Drive(24 * 221, Home, Midway).Map();

        Assert.Equal([StampStyle.Classic, StampStyle.Reunion], new long[] { 2, 3 }.Select(map.StyleOf));
    }

    [Fact]
    public void ATripAcrossTheDateLine_DoesNotGoRoundTheWorld()
    {
        Assert.Equal(2, new HexGrid(-15).CellsAlong([(-16.8, 179.99), (-16.8, -179.99)]).Count);
    }

    [Fact]
    public void WithoutTrips_ThereIsNothing()
    {
        var map = new Log().Map();

        Assert.Empty(map.Areas());
        Assert.Empty(map.Towns([]));
        Assert.Empty(map.Feats(null, []));
        Assert.Null(map.UsualStop());
        Assert.Equal([StampStyle.Classic], map.Styles());
    }
}
