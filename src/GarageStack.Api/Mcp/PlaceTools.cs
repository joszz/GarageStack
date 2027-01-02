using System.ComponentModel;
using GarageStack.Api.Endpoints;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace GarageStack.Api.Mcp;

/// <summary>Where the car goes: the places its trips ended at, and the visits to one of them.</summary>
[McpServerToolType]
internal sealed class PlaceTools(McpContext context, ITripRepository trips, ICommutePlaceRepository places)
{
    /// <summary>The most places or visits one answer lists.</summary>
    internal const int MaxRows = 100;

    internal const int DefaultDays = 365;

    [McpServerTool(Name = "get_visited_places", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The places the car went to in a period, the most visited first (at most 100): how often, when last, how long it usually stayed, coordinates, the address when known, and the driver's own name for a saved place (kind home, work or other). Use this for how often or how long the car was somewhere. Default the last 365 days, at most 3660.")]
    public async Task<McpVisitedPlaces> GetVisitedPlaces(
        [Description("The car's VIN; leave out when there is one car.")] string? vin = null,
        [Description("First day, yyyy-MM-dd, included.")] string? from = null,
        [Description("Last day, yyyy-MM-dd, included; default today.")] string? to = null,
        [Description("IANA time zone the days and times are in, such as Europe/Amsterdam; default the server's.")] string? timeZone = null,
        CancellationToken ct = default)
    {
        var (period, read) = await ReadAsync(vin, from, to, timeZone, ct);
        var found = VisitedPlaces.List(read.Trips, read.Saved, read.Until);
        return new McpVisitedPlaces(
            period.First, period.Last, found.Count, found.Count > MaxRows,
            [.. found.Take(MaxRows).Select(p => McpVisitedPlace.From(p, period))]);
    }

    [McpServerTool(Name = "get_place_visits", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Every visit in a period to one place, newest first (at most 100): when the car arrived, how long it stayed and how far the trip there was. Name the place by its latestTripId from get_visited_places and pass the same period. Default the last 365 days, at most 3660.")]
    public async Task<McpPlaceVisits> GetPlaceVisits(
        [Description("The place's latestTripId, from get_visited_places; the id of any trip that ended there does too.")] long tripId,
        [Description("The car's VIN; leave out when there is one car.")] string? vin = null,
        [Description("First day, yyyy-MM-dd, included.")] string? from = null,
        [Description("Last day, yyyy-MM-dd, included; default today.")] string? to = null,
        [Description("IANA time zone the days and times are in, such as Europe/Amsterdam; default the server's.")] string? timeZone = null,
        CancellationToken ct = default)
    {
        var (period, read) = await ReadAsync(vin, from, to, timeZone, ct);
        var visits = VisitedPlaces.VisitsTo(tripId, read.Trips, read.Saved, read.Until)
            ?? throw new McpException(
                $"Trip {tripId} is no visit between {period.First:yyyy-MM-dd} and {period.Last:yyyy-MM-dd}. Call get_visited_places with the same period and pass a place's latestTripId.");
        return new McpPlaceVisits(
            period.First, period.Last, visits.Count, visits.Count > MaxRows,
            [.. visits.Take(MaxRows).Select(v => new McpPlaceVisit(
                v.TripId, period.Local(v.ArrivedAt), McpTime.Round(v.StayMinutes, 0), Math.Round(v.DistanceKm, 1)))]);
    }

    private async Task<(McpPeriod Period, VisitedPlaceEndpoints.Period Read)> ReadAsync(
        string? vin, string? from, string? to, string? timeZone, CancellationToken ct)
    {
        var vehicle = await context.VehicleAsync(vin, ct);
        var period = context.Period(from, to, timeZone, DefaultDays, VehicleEndpoints.LongestStatisticsDays);
        var (start, end) = period.Utc;
        return (period, await VisitedPlaceEndpoints.LoadAsync(trips, places, vehicle.Id, start, end, context.UtcNow, ct));
    }
}

internal sealed record McpVisitedPlaces(DateOnly From, DateOnly To, int PlaceCount, bool Truncated, IReadOnlyList<McpVisitedPlace> Places);

/// <summary>A place the car went to. <c>Kind</c> and <c>Name</c> only for one the driver saved.</summary>
internal sealed record McpVisitedPlace(
    string? Kind,
    string? Name,
    string? Address,
    double Latitude,
    double Longitude,
    int Visits,
    DateTimeOffset LastVisitAt,
    double? TypicalStayMinutes,
    long LatestTripId)
{
    public static McpVisitedPlace From(VisitedPlace p, McpPeriod period) => new(
        p.Saved?.Kind.ToString().ToLowerInvariant(),
        p.Saved?.Label,
        McpPlace.Describe(p.Address),
        Math.Round(p.Latitude, 6),
        Math.Round(p.Longitude, 6),
        p.Visits,
        period.Local(p.LastVisitAt),
        McpTime.Round(p.TypicalStayMinutes, 0),
        p.LatestTripId);
}

internal sealed record McpPlaceVisits(DateOnly From, DateOnly To, int VisitCount, bool Truncated, IReadOnlyList<McpPlaceVisit> Visits);

/// <summary>A visit. <c>StayMinutes</c> is left out while the car is still there, or when nothing saw it leave.</summary>
internal sealed record McpPlaceVisit(long TripId, DateTimeOffset ArrivedAt, double? StayMinutes, double DistanceKm);
