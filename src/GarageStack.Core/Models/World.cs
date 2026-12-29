using System.Text.Json.Serialization;
using GarageStack.Core.Helpers;

namespace GarageStack.Core.Models;

/// <summary>
/// What My world reads off one saved trip's fixes: the hexagons it ran through, how high it went,
/// how much of it was in the dark and its route in a few points. Worked out once and kept, so
/// opening the page does not read every fix the car ever sent. Everything in it can be worked out
/// again: <see cref="Stamp"/> tells when the trip has changed since.
/// </summary>
public class TripTrace
{
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    /// <summary>
    /// The trip. No foreign key: joining two trips deletes the second and undoing it brings the
    /// same id back, and demo trips are not in the database at all.
    /// </summary>
    public long TripId { get; set; }

    /// <summary>A fingerprint of the trip as it was read (<see cref="Helpers.TripTraces.StampOf"/>).</summary>
    public string Stamp { get; set; } = "";

    /// <summary>The hexagons, packed (<see cref="Helpers.HexCell.Pack"/>), in the order the car reached them.</summary>
    public long[] Cells { get; set; } = [];

    /// <summary>The lowest and highest the GPS put the car, in metres; null when it reported no height.</summary>
    public double? LowestM { get; set; }
    public double? HighestM { get; set; }

    /// <summary>How much of the trip was driven with the sun down, 0 to 1.</summary>
    public double DarkShare { get; set; }

    /// <summary>The route in at most <see cref="WorldLimits.RoutePoints"/> points: latitude, longitude, latitude, ...</summary>
    public double[] Route { get; set; } = [];
}

/// <summary>
/// A piece of the map whose town is known, from OpenStreetMap: a town by its boundary, or, where the
/// map has none, a box around the position that was asked about. Shared by every car, as towns are.
/// Names are the town's own, in its own language, as its stamp would be printed there.
/// </summary>
public class TownArea
{
    public int Id { get; set; }

    /// <summary>What tells the town from others of the same name (<see cref="KeyOf"/>); empty where there is no town.</summary>
    public string TownKey { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>The state, province or region, and its code, such as "RJ" for BR-RJ; null where the country has none.</summary>
    public string? Region { get; set; }
    public string? RegionCode { get; set; }

    /// <summary>ISO 3166-1, in capitals.</summary>
    public string? CountryCode { get; set; }

    public double MinLatitude { get; set; }
    public double MaxLatitude { get; set; }
    public double MinLongitude { get; set; }
    public double MaxLongitude { get; set; }

    /// <summary>
    /// The boundary as JSON: rings of [latitude, longitude], the largest first. Null for an area
    /// without one.
    /// </summary>
    public string? OutlineJson { get; set; }

    /// <summary>
    /// The area reaches no further than its box, though its town may: a position the simplified
    /// boundary leaves out, a town mapped as a point, or a county standing in for a place without a
    /// town, which must not cover the towns inside it.
    /// </summary>
    public bool IsBox { get; set; }

    /// <summary>Whether the sea coast runs through the town; null until looked up.</summary>
    public bool? IsCoastal { get; set; }

    public DateTime FetchedAt { get; set; }

    /// <summary>Where there is no town now there may be one mapped later, so that answer ends; null for a town.</summary>
    public DateTime? ExpiresAt { get; set; }

    /// <summary>False for a stretch of map without a town: the sea, the outback.</summary>
    public bool IsTown => TownKey.Length > 0;

    /// <summary>
    /// The town's key. <paramref name="mapId"/> is what the map calls the town's own boundary: a
    /// region may have several towns of one name, as Pennsylvania has its Washingtons. Without a
    /// boundary the name has to do.
    /// </summary>
    public static string KeyOf(string name, string? region, string? regionCode, string? countryCode, string? mapId = null)
    {
        // The name gives way to the rest when it is too long, not the id that tells it apart.
        var (before, after) = ($"{countryCode}|{(regionCode ?? region).Truncate(WorldLimits.RegionKeyMaxLength)}|", mapId is null ? "" : $"|{mapId}");
        return before + name.Truncate(WorldLimits.TownKeyMaxLength - before.Length - after.Length) + after;
    }

    /// <summary>
    /// A box round a county, a town that is only a point, or no town at all: it stands for several
    /// kilometres nobody asked about, where there may be a village after all.
    /// </summary>
    public bool IsWideBox => IsBox && MaxLatitude - MinLatitude > WorldLimits.WideBoxDegrees;

    /// <summary>The middle of the box: the position that was asked about.</summary>
    public (double Latitude, double Longitude) Middle => ((MinLatitude + MaxLatitude) / 2, (MinLongitude + MaxLongitude) / 2);
}

/// <summary>What the driver made of a town: whether it counts as a visit, a note and a photo.</summary>
public class TownMark
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;
    public string TownKey { get; set; } = "";

    /// <summary>What the driver says it was; null leaves it to how long the car stayed.</summary>
    public TownVisitKind? Kind { get; set; }

    public string? Note { get; set; }
    public int? PhotoId { get; set; }
}

/// <summary>Towns the driver put together under a name of their own, such as "Weekends at the coast".</summary>
public class TownCollection
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;
    public string Name { get; set; } = "";
    public List<string> TownKeys { get; set; } = [];
}

/// <summary>
/// What the driver made of a trip's stamp in the album. A trip without one shows its destination as
/// the title, in the style it earned.
/// </summary>
public class TripKeepsake
{
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    /// <summary>The trip; no foreign key, as for <see cref="TripTrace.TripId"/>, so an undone join finds it again.</summary>
    public long TripId { get; set; }

    public string? Title { get; set; }
    public StampStyle? Style { get; set; }
    public int? PhotoId { get; set; }

    /// <summary>
    /// Whether the driver took it out of the album. A star on the trip puts it back for as long as it
    /// has one, and making something of the stamp then puts it back for good.
    /// </summary>
    public bool IsLeftOut { get; set; }

    /// <summary>Whether the driver made something of the stamp: it then stays, whatever the trip is remembered for.</summary>
    public bool IsPersonal => Title is not null || Style is not null || PhotoId is not null;
}

/// <summary>
/// How far a car's charges have been searched for the first one away from home, and that charge once
/// found. Charges are rebuilt from the telemetry, years of which take minutes to read, so the search
/// goes on where it stopped. What it found stays: moving house does not change what was away then.
/// </summary>
public class ChargeAwaySearch
{
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    /// <summary>Whether home was the place the driver saved, rather than where the car stops most.</summary>
    public bool HomeWasSaved { get; set; }

    public DateTime SearchedUntil { get; set; }
    public DateTime? FoundAt { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}

/// <summary>A photo put with a town or a trip, already made small by the browser.</summary>
public class WorldPhoto
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;
    public string ContentType { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public DateTime CreatedAt { get; set; }
}

public static class WorldLimits
{
    public const int StampLength = 16;
    public const int RoutePoints = 60;
    public const int TownKeyMaxLength = 200;
    public const int RegionKeyMaxLength = 40;
    public const double WideBoxDegrees = 0.05;
    public const int NameMaxLength = 160;
    public const int CodeMaxLength = 16;
    public const int NoteMaxLength = 500;
    public const int TitleMaxLength = 40;
    public const int CollectionNameMaxLength = 40;
    public const int MaxCollections = 30;
    public const int ContentTypeMaxLength = 20;

    /// <summary>The browser sends a photo of a few hundred kB; nginx lets no more than 1 MB through either.</summary>
    public const int PhotoMaxBytes = 1_000_000;

    /// <summary>
    /// How long a car stays in a town, arrival to departure, before it counts as a visit: a charge
    /// or a coffee on the way through does not.
    /// </summary>
    public static readonly TimeSpan VisitAtLeast = TimeSpan.FromHours(1);
}

/// <summary>How the car came to a town.</summary>
[JsonConverter(typeof(TownVisitKindJsonConverter))]
public enum TownVisitKind
{
    /// <summary>It drove through, or stopped only briefly.</summary>
    [JsonStringEnumMemberName("passage")]
    Passage,

    [JsonStringEnumMemberName("visit")]
    Visit,
}

/// <summary>Reads and writes a kind by name only, as <see cref="TripPurposeJsonConverter"/> does.</summary>
public sealed class TownVisitKindJsonConverter()
    : JsonStringEnumConverter<TownVisitKind>(namingPolicy: null, allowIntegerValues: false);

/// <summary>
/// The scenes a trip's stamp can show. All but the first are earned by a trip that did what the
/// scene is of, and can be put on any stamp from then on. The names are the picture files' too.
/// </summary>
[JsonConverter(typeof(StampStyleJsonConverter))]
public enum StampStyle
{
    [JsonStringEnumMemberName("classic")]
    Classic,

    /// <summary>It ended in a town by the sea.</summary>
    [JsonStringEnumMemberName("coast")]
    Coast,

    /// <summary>It climbed or came down 500 m or more.</summary>
    [JsonStringEnumMemberName("mountain")]
    Mountain,

    /// <summary>More than half of it was driven with the sun down.</summary>
    [JsonStringEnumMemberName("night")]
    Night,

    /// <summary>It crossed from one state, province or region into another.</summary>
    [JsonStringEnumMemberName("border")]
    Border,

    /// <summary>It brought the car to its first new town of the year.</summary>
    [JsonStringEnumMemberName("debut")]
    Debut,

    /// <summary>It came back to a town the car had not been in for half a year.</summary>
    [JsonStringEnumMemberName("reunion")]
    Reunion,
}

/// <summary>Reads and writes a style by name only, as <see cref="TripPurposeJsonConverter"/> does.</summary>
public sealed class StampStyleJsonConverter()
    : JsonStringEnumConverter<StampStyle>(namingPolicy: null, allowIntegerValues: false);

/// <summary>Why a trip has a stamp in the album.</summary>
[JsonConverter(typeof(StampReasonJsonConverter))]
public enum StampReason
{
    /// <summary>It brought the car to a town for its first visit.</summary>
    [JsonStringEnumMemberName("firstVisit")]
    FirstVisit,

    /// <summary>It came back to a town the car had not been in for half a year.</summary>
    [JsonStringEnumMemberName("reunion")]
    Reunion,

    /// <summary>It went to the sea, for the first time in a month.</summary>
    [JsonStringEnumMemberName("coast")]
    Coast,

    /// <summary>It crossed into another state, province or region, for the first time in a month.</summary>
    [JsonStringEnumMemberName("border")]
    Border,

    /// <summary>It climbed or came down 500 m or more, for the first time in a month.</summary>
    [JsonStringEnumMemberName("mountain")]
    Mountain,

    /// <summary>It was the longest until then, and 100 km or more.</summary>
    [JsonStringEnumMemberName("longest")]
    Longest,

    /// <summary>The driver starred it, or gave its stamp a title, style or photo.</summary>
    [JsonStringEnumMemberName("chosen")]
    Chosen,

    /// <summary>It earned a badge.</summary>
    [JsonStringEnumMemberName("badge")]
    Badge,
}

/// <summary>Reads and writes a reason by name only, as <see cref="TripPurposeJsonConverter"/> does.</summary>
public sealed class StampReasonJsonConverter()
    : JsonStringEnumConverter<StampReason>(namingPolicy: null, allowIntegerValues: false);

/// <summary>What a badge is for.</summary>
[JsonConverter(typeof(WorldFeatKindJsonConverter))]
public enum WorldFeatKind
{
    /// <summary>So many hexagons explored.</summary>
    [JsonStringEnumMemberName("areas")]
    Areas,

    /// <summary>So much on the odometer.</summary>
    [JsonStringEnumMemberName("distance")]
    Distance,

    /// <summary>The first trip of a hundred kilometres or miles.</summary>
    [JsonStringEnumMemberName("longTrip")]
    LongTrip,

    /// <summary>The highest the car has been, once that is well above where it lives.</summary>
    [JsonStringEnumMemberName("highest")]
    Highest,

    /// <summary>The first trip to a town by the sea.</summary>
    [JsonStringEnumMemberName("coast")]
    Coast,

    /// <summary>The first trip into another state, province or region.</summary>
    [JsonStringEnumMemberName("region")]
    Region,

    /// <summary>The first charge away from home.</summary>
    [JsonStringEnumMemberName("chargeAway")]
    ChargeAway,

    /// <summary>So many towns visited.</summary>
    [JsonStringEnumMemberName("towns")]
    Towns,
}

/// <summary>Reads and writes a kind by name only, as <see cref="TripPurposeJsonConverter"/> does.</summary>
public sealed class WorldFeatKindJsonConverter()
    : JsonStringEnumConverter<WorldFeatKind>(namingPolicy: null, allowIntegerValues: false);
