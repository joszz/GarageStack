using System.ComponentModel;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace GarageStack.Api.Mcp;

/// <summary>The saved trips, and the route of one.</summary>
[McpServerToolType]
internal sealed class TripTools(McpContext context, ITripRepository trips)
{
    /// <summary>The most trips one answer lists, newest first: more would not fit a small model's context.</summary>
    internal const int MaxTrips = 200;

    /// <summary>The most route points one answer holds.</summary>
    internal const int MaxRoutePoints = 300;

    [McpServerTool(Name = "get_trips", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List the saved trips in a period, newest first (at most 200): times, distance, start and end coordinates and address when known, speeds, energy or fuel used, purpose and notes. Default the last 30 days, at most 366.")]
    public async Task<McpTripList> GetTrips(
        [Description("The car's VIN; leave out when there is one car.")] string? vin = null,
        [Description("First day, yyyy-MM-dd, included.")] string? from = null,
        [Description("Last day, yyyy-MM-dd, included; default today.")] string? to = null,
        [Description("IANA time zone the days and times are in, such as Europe/Amsterdam; default the server's.")] string? timeZone = null,
        [Description("Also list the trips the driver hid.")] bool includeHidden = false,
        CancellationToken ct = default)
    {
        var vehicle = await context.VehicleAsync(vin, ct);
        var vehicleType = context.VehicleType(vehicle);
        var period = context.Period(from, to, timeZone, defaultDays: 30, maxDays: 366);
        var (start, end) = period.Utc;

        var found = (await trips.GetLogAsync(vehicle.Id, start, end, ct))
            .Where(t => includeHidden || !t.IsHidden)
            .OrderByDescending(t => t.StartedAt)
            .ToList();
        return new McpTripList(
            period.First, period.Last, found.Count, found.Count > MaxTrips,
            [.. found.Take(MaxTrips).Select(t => McpTrip.From(t, vehicleType, period))]);
    }

    [McpServerTool(Name = "get_trip_route", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The route of one saved trip (its id from get_trips) as GPS points in order, each with its time and speed, thinned to at most 300 points.")]
    public async Task<McpTripRoute> GetTripRoute(
        [Description("The trip's id, from get_trips.")] long tripId,
        [Description("The car's VIN; leave out when there is one car.")] string? vin = null,
        [Description("IANA time zone for the times, such as Europe/Amsterdam; default the server's.")] string? timeZone = null,
        CancellationToken ct = default)
    {
        var vehicle = await context.VehicleAsync(vin, ct);
        var zone = context.Zone(timeZone);
        var entry = (await trips.GetLogEntriesAsync(vehicle.Id, [tripId], ct)).SingleOrDefault()
            ?? throw new McpException($"This car has no saved trip {tripId}. Call get_trips for the ids.");

        // Read as the export reads routes: get_trips lists hidden trips when asked, so their route
        // is here to be had too, and the map's trips leave them out.
        IReadOnlyList<TripPoint> points = [];
        await foreach (var route in trips.GetRoutesAsync(vehicle.Id, entry.StartedAt, entry.StartedAt.AddSeconds(1), ct))
            if (route.Id == tripId) points = route.Points;
        return new McpTripRoute(
            tripId,
            McpTime.Local(entry.StartedAt, zone),
            McpTime.Local(entry.EndedAt, zone),
            Math.Round(entry.DistanceKm, 1),
            points.Count,
            [.. Thin(points, MaxRoutePoints).Select(p => new McpRoutePoint(
                McpTime.Local(p.RecordedAt, zone), Math.Round(p.Latitude, 6), Math.Round(p.Longitude, 6), McpTime.Round(p.Speed, 0)))]);
    }

    /// <summary>At most <paramref name="max"/> points, evenly spread, the first and the last always kept.</summary>
    internal static IReadOnlyList<T> Thin<T>(IReadOnlyList<T> points, int max)
    {
        if (points.Count <= max) return points;
        var step = (points.Count - 1) / (double)(max - 1);
        return [.. Enumerable.Range(0, max).Select(i => points[(int)Math.Round(i * step)])];
    }
}

internal sealed record McpTripList(DateOnly From, DateOnly To, int TripCount, bool Truncated, IReadOnlyList<McpTrip> Trips);

/// <summary>
/// A saved trip. <c>FuelLitres</c> is what a plain hybrid burned on it, as the trip log shows it;
/// a plug-in car's energy per trip is left out, as there (see <see cref="DrivingSummary.TripFuelLitres"/>).
/// </summary>
internal sealed record McpTrip(
    long Id,
    DateTimeOffset StartedAt,
    DateTimeOffset EndedAt,
    double DurationMinutes,
    double DistanceKm,
    McpPlace Start,
    McpPlace End,
    double? OdometerStartKm,
    double? MaxSpeedKmh,
    double? AverageMovingSpeedKmh,
    double? FuelLitres,
    string? Purpose,
    string? Notes,
    bool? Favourite,
    bool? Hidden,
    bool? RouteGuessed)
{
    public static McpTrip From(TripLogEntry t, string vehicleType, McpPeriod period) =>
        new(
            t.Id,
            period.Local(t.StartedAt),
            period.Local(t.EndedAt),
            Math.Round((t.EndedAt - t.StartedAt).TotalMinutes),
            Math.Round(t.DistanceKm, 1),
            McpPlace.From(t.StartLatitude, t.StartLongitude, t.StartPlace),
            McpPlace.From(t.EndLatitude, t.EndLongitude, t.EndPlace),
            McpTime.Round(t.OdometerStartKm, 0),
            McpTime.Round(t.MaxSpeedKmh, 0),
            McpTime.Round(t.AvgMovingSpeedKmh, 0),
            McpTime.Round(DrivingSummary.TripFuelLitres(t.CounterUsed, vehicleType), 2),
            t.Purpose?.ToString().ToLowerInvariant(),
            t.Notes,
            t.IsFavourite ? true : null,
            t.IsHidden ? true : null,
            // No poll caught the car driving it: its route is a straight line.
            t.IsUnseen ? true : null);
}

/// <summary>Where a trip began or ended; the address only once someone looked it up in the trip log.</summary>
internal sealed record McpPlace(double Latitude, double Longitude, string? Address)
{
    public static McpPlace From(double latitude, double longitude, PlaceAddress? place) =>
        new(Math.Round(latitude, 6), Math.Round(longitude, 6), Describe(place));

    internal static string? Describe(PlaceAddress? place)
    {
        if (place is null || place.IsEmpty) return null;
        if (!string.IsNullOrWhiteSpace(place.DisplayName)) return place.DisplayName;
        var street = string.Join(' ', new[] { place.Road, place.HouseNumber }.Where(p => !string.IsNullOrWhiteSpace(p)));
        var parts = new[] { street, place.City, place.CountryCode?.ToUpperInvariant() }.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }
}

internal sealed record McpTripRoute(
    long TripId, DateTimeOffset StartedAt, DateTimeOffset EndedAt, double DistanceKm, int RecordedPoints,
    IReadOnlyList<McpRoutePoint> Points);

internal sealed record McpRoutePoint(DateTimeOffset At, double Latitude, double Longitude, double? SpeedKmh);
