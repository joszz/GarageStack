namespace GarageStack.Core.Models;

/// <summary>Where a car has been, as My world shows it.</summary>
/// <param name="GridLatitude">The latitude the hexagons are 1 km² at (HexGrid): what turns an area's q and r into a place on the map.</param>
/// <param name="Areas">Every hexagon the car has been in.</param>
/// <param name="Towns">Every town it has been in, the newest first.</param>
/// <param name="Feats">The badges it earned, oldest first. One for a distance comes once in kilometres and once in miles.</param>
/// <param name="Collections">The driver's own groups of towns.</param>
/// <param name="TripsPending">Trips not read yet: a long history is read a part at a time, so ask again while this is above 0.</param>
/// <param name="PlacesPending">Whether the car has been where no town is known yet, for the lookup to find.</param>
public sealed record WorldView(
    int GridLatitude,
    IReadOnlyList<WorldArea> Areas,
    IReadOnlyList<WorldTown> Towns,
    IReadOnlyList<WorldFeat> Feats,
    IReadOnlyList<WorldCollection> Collections,
    int TripsPending,
    bool PlacesPending);

/// <summary>A hexagon the car has been in: its column and row, the day it was first there and on how many days since.</summary>
public sealed record WorldArea(int Q, int R, DateOnly FirstOn, int Days);

/// <summary>A town the car has been in.</summary>
/// <param name="Id">The town, for the endpoints that change it.</param>
/// <param name="Name">Its name, in its own language.</param>
/// <param name="Region">The state, province or region; null where the country has none.</param>
/// <param name="RegionCode">Its short code, such as RJ; null when it has none.</param>
/// <param name="CountryCode">ISO 3166-1, in capitals.</param>
/// <param name="InkIndex">Which of the towns visited, or of those passed through, this is in the order the car first came there, from 0: what the inks of its stamp go by.</param>
/// <param name="Kind">Whether the car visited or only passed through.</param>
/// <param name="KindIsManual">Whether the driver said so.</param>
/// <param name="FirstOn">The day of the first visit, or of passing through first.</param>
/// <param name="LastOn">The last day the car was there.</param>
/// <param name="Visits">On how many days it arrived for a visit; 0 for a passage.</param>
/// <param name="Days">On how many days it was there at all.</param>
/// <param name="AreaCount">How many of its hexagons the car has been in.</param>
/// <param name="Outline">Its boundary as rings of [latitude, longitude], the largest first; null when the map has none.</param>
/// <param name="Note">The driver's note.</param>
/// <param name="PhotoId">The driver's photo.</param>
/// <param name="Trips">The newest trips that brought the car there.</param>
public sealed record WorldTown(
    int Id,
    string Name,
    string? Region,
    string? RegionCode,
    string? CountryCode,
    int InkIndex,
    TownVisitKind Kind,
    bool KindIsManual,
    DateOnly FirstOn,
    DateOnly LastOn,
    int Visits,
    int Days,
    int AreaCount,
    IReadOnlyList<double[][]>? Outline,
    string? Note,
    int? PhotoId,
    IReadOnlyList<WorldTownTrip> Trips);

public sealed record WorldTownTrip(long Id, DateTime StartedAt, double DistanceKm);

/// <summary>A badge the car earned.</summary>
/// <param name="Kind">What it is for.</param>
/// <param name="Value">The figure on it: how many, how far or how high (in metres). Null for one without a figure.</param>
/// <param name="Unit">km or mi for a distance; null for the rest.</param>
/// <param name="EarnedOn">The day; null when it was before the first trip GarageStack recorded.</param>
/// <param name="TripId">The trip that earned it.</param>
/// <param name="TripStartedAt">When that trip left, which the map finds it by.</param>
/// <param name="Town">The town or region it was earned in, by name.</param>
public sealed record WorldFeat(
    WorldFeatKind Kind,
    double? Value,
    string? Unit,
    DateOnly? EarnedOn,
    long? TripId,
    DateTime? TripStartedAt,
    string? Town);

/// <summary>Towns the driver put together, by their ids.</summary>
public sealed record WorldCollection(int Id, string Name, IReadOnlyList<int> TownIds);

/// <summary>What one trip added to My world.</summary>
/// <param name="NewAreas">How many hexagons the car had never been in before it.</param>
/// <param name="NewTowns">The towns it brought the car to, or through, for the first time.</param>
/// <param name="Feats">The badges it earned.</param>
/// <param name="PlacesPending">Whether it ran where no town is known yet, for the lookup to find.</param>
public sealed record WorldTripNews(
    int NewAreas,
    IReadOnlyList<WorldTown> NewTowns,
    IReadOnlyList<WorldFeat> Feats,
    bool PlacesPending);

/// <summary>The album: a stamp for every trip worth remembering, the newest first, and the styles they may have.</summary>
public sealed record WorldAlbum(IReadOnlyList<WorldStamp> Stamps, IReadOnlyList<StampStyle> Styles);

/// <summary>A trip as a stamp.</summary>
/// <param name="TripId">The trip.</param>
/// <param name="StartedAt">When it was driven.</param>
/// <param name="DistanceKm">How far, as the trip log counts it.</param>
/// <param name="Title">What the driver called it; null shows the town it ended in.</param>
/// <param name="Town">The town it ended in; null when not known.</param>
/// <param name="RegionCode">The code for the postmark: the region's, or the country's where that has no letters.</param>
/// <param name="Style">The scene on it.</param>
/// <param name="EarnedStyle">The scene the trip earned itself, which it has until the driver chooses another.</param>
/// <param name="PhotoId">The driver's photo, shown in place of the scene.</param>
/// <param name="Notes">The trip's notes from the trip log.</param>
/// <param name="Route">The route in a few points: latitude, longitude, latitude, ...</param>
/// <param name="Reason">Why it is in the album.</param>
/// <param name="Badges">The badges it earned, when they are the only reason. One for a distance is in km or in mi: a reader leaves out a stamp whose badges are all in the other unit.</param>
public sealed record WorldStamp(
    long TripId,
    DateTime StartedAt,
    double DistanceKm,
    string? Title,
    string? Town,
    string? RegionCode,
    StampStyle Style,
    StampStyle EarnedStyle,
    int? PhotoId,
    string? Notes,
    IReadOnlyList<double> Route,
    StampReason Reason,
    IReadOnlyList<WorldFeat> Badges);
