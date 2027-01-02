using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Api.Endpoints;

/// <summary>Where the car goes: the places its saved trips ended at, and the visits to each.</summary>
public static class VisitedPlaceEndpoints
{
    public static IEndpointRouteBuilder MapVisitedPlaceEndpoints(this IEndpointRouteBuilder app)
    {
        // The clock, not request input.
        var clock = app.ServiceProvider.GetRequiredService<TimeProvider>();
        var group = app.MapGroup("/api/vehicles/{vin}/visited-places")
            .WithTags("Trips")
            .RequireAuthorization()
            .ResolvesVehicle();

        group.MapGet("/", async (
            HttpContext httpContext, ITripRepository trips, ICommutePlaceRepository places,
            DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) =>
        {
            var (period, error) = await ReadAsync(httpContext, trips, places, from, to, clock, ct);
            return period is null ? error! : Results.Ok(VisitedPlaces.List(period.Trips, period.Saved, period.Until));
        })
        .Produces<VisitedPlace[]>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("List the places the car went to in a period (all of its trips without one), the most visited first, with how often, when last and how long it usually stayed");

        group.MapGet("/{tripId:long}/visits", async (
            HttpContext httpContext, long tripId, ITripRepository trips, ICommutePlaceRepository places,
            DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) =>
        {
            var (period, error) = await ReadAsync(httpContext, trips, places, from, to, clock, ct);
            if (period is null) return error!;
            return VisitedPlaces.VisitsTo(tripId, period.Trips, period.Saved, period.Until) is { } visits
                ? Results.Ok(visits)
                : Results.NotFound();
        })
        .Produces<PlaceVisit[]>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("List the visits in a period to the place a trip ended at, newest first");

        return app;
    }

    private static async Task<(Period? Period, IResult? Error)> ReadAsync(
        HttpContext httpContext, ITripRepository trips, ICommutePlaceRepository places,
        DateTimeOffset? from, DateTimeOffset? to, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (DateRange.TryResolve(from, to, DateRange.LongestStatisticsSpan, DateRange.LongestStatisticsSpan, now, out var start, out var end) is { } error)
            return (null, error);

        var vehicle = httpContext.ResolvedVehicle();
        return (await LoadAsync(trips, places, vehicle.Id, start, end, now, ct), null);
    }

    /// <summary>What the places visited from <paramref name="start"/> up to <paramref name="end"/> are worked out from.</summary>
    internal static async Task<Period> LoadAsync(
        ITripRepository trips, ICommutePlaceRepository places, int vehicleId,
        DateTime start, DateTime end, DateTime now, CancellationToken ct)
    {
        // Up to now, whatever the period: the trip after it tells how long the last visit in it was.
        var log = await trips.GetLogAsync(vehicleId, start, end > now ? end : now, ct);
        return new Period(log, await places.ListAsync(vehicleId, ct), end);
    }

    internal sealed record Period(IReadOnlyList<TripLogEntry> Trips, IReadOnlyList<CommutePlace> Saved, DateTime Until);
}
