using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// A vehicle's favourite routes, and the runs of each: the trips between its two ends, found when
/// asked for, so a route that moves takes its runs with it.
/// </summary>
public static class FavouriteRouteEndpoints
{
    public static IEndpointRouteBuilder MapFavouriteRouteEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/vehicles/{vin}/favourite-routes")
            .WithTags("Favourite routes")
            .RequireAuthorization()
            .ResolvesVehicle();

        group.MapGet("/", async (
            HttpContext httpContext, IFavouriteRouteRepository routes, ITripRepository trips, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            List<FavouriteRouteDto> listed = [];
            // One after the other: they share the request's database context.
            foreach (var route in await routes.ListAsync(vehicle.Id, ct))
                listed.Add(await ToDtoAsync(vehicle.Id, route, trips, ct));
            return Results.Ok(listed);
        })
        .Produces<FavouriteRouteDto[]>()
        .WithSummary("List the vehicle's favourite routes, each with what its runs add up to");

        group.MapGet("/{id:int}/runs", async (
            HttpContext httpContext, int id, IFavouriteRouteRepository routes, ITripRepository trips, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            if (await routes.GetAsync(vehicle.Id, id, ct) is not { } route) return Results.NotFound();

            var runs = await trips.GetRouteRunsAsync(vehicle.Id, route, ct);
            return Results.Ok(new FavouriteRouteRuns(ToDto(route, RouteRunSummary.From([.. runs])), runs));
        })
        .Produces<FavouriteRouteRuns>()
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Get a favourite route with every run of it, oldest first, as the trip log shows them");

        group.MapPost("/", async (
            HttpContext httpContext, FavouriteRouteRequest req, IFavouriteRouteRepository routes, ITripRepository trips, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);
            if ((await routes.ListAsync(vehicle.Id, ct)).Count >= FavouriteRouteLimits.MaxPerVehicle)
                return ApiProblems.BadRequest(new ValidationError("favouriteRoute.limitReached",
                    $"A vehicle can have at most {FavouriteRouteLimits.MaxPerVehicle} favourite routes"));

            var route = new FavouriteRoute { VehicleId = vehicle.Id };
            Apply(route, req);
            await routes.AddAsync(route, ct);

            return Results.Ok(await ToDtoAsync(vehicle.Id, route, trips, ct));
        })
        .Produces<FavouriteRouteDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Save a favourite route by its two ends");

        group.MapPut("/{id:int}", async (
            HttpContext httpContext, int id, FavouriteRouteRequest req, IFavouriteRouteRepository routes, ITripRepository trips, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);
            var route = await routes.UpdateAsync(vehicle.Id, id, r => Apply(r, req), ct);
            return route is null ? Results.NotFound() : Results.Ok(await ToDtoAsync(vehicle.Id, route, trips, ct));
        })
        .Produces<FavouriteRouteDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Rename a favourite route, move its ends, or change how near a run has to start and stop");

        group.MapDelete("/{id:int}", async (
            HttpContext httpContext, int id, IFavouriteRouteRepository routes, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            return await routes.DeleteAsync(vehicle.Id, id, ct) ? Results.NoContent() : Results.NotFound();
        })
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Remove a favourite route; its runs stay in the trip log");

        return app;
    }

    internal static ValidationError? Validate(FavouriteRouteRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            return new("favouriteRoute.nameRequired", "name is required");
        if (req.Name.Trim().Length > FavouriteRouteLimits.NameMaxLength)
            return new("favouriteRoute.nameTooLong", $"name may not exceed {FavouriteRouteLimits.NameMaxLength} characters");
        if (!IsPosition(req.StartLatitude, req.StartLongitude) || !IsPosition(req.EndLatitude, req.EndLongitude))
            return new("favouriteRoute.invalidPosition",
                "startLatitude, startLongitude, endLatitude and endLongitude are required and must be positions on Earth");
        if (req.RadiusMeters is < FavouriteRouteLimits.MinRadiusMeters or > FavouriteRouteLimits.MaxRadiusMeters)
            return new("favouriteRoute.invalidRadius",
                $"radiusMeters must be between {FavouriteRouteLimits.MinRadiusMeters} and {FavouriteRouteLimits.MaxRadiusMeters}");
        return null;
    }

    private static bool IsPosition(double? latitude, double? longitude) =>
        latitude is { } lat && double.IsFinite(lat) && lat is >= -90 and <= 90
        && longitude is { } lon && double.IsFinite(lon) && lon is >= -180 and <= 180;

    // Only called once Validate has passed.
    private static void Apply(FavouriteRoute route, FavouriteRouteRequest req)
    {
        route.Name = req.Name!.Trim();
        route.StartLatitude = req.StartLatitude!.Value;
        route.StartLongitude = req.StartLongitude!.Value;
        route.EndLatitude = req.EndLatitude!.Value;
        route.EndLongitude = req.EndLongitude!.Value;
        route.RadiusMeters = req.RadiusMeters ?? FavouriteRouteLimits.DefaultRadiusMeters;
        route.BothWays = req.BothWays ?? true;
        // Left out, a change keeps the route's choice, and a new route stays quiet.
        if (req.Notify is { } notify) route.Notify = notify;
    }

    private static async Task<FavouriteRouteDto> ToDtoAsync(int vehicleId, FavouriteRoute route, ITripRepository trips, CancellationToken ct) =>
        ToDto(route, RouteRunSummary.From([.. await trips.GetRouteRunsAsync(vehicleId, route, ct)]));

    private static FavouriteRouteDto ToDto(FavouriteRoute r, RouteRunSummary summary) =>
        new(r.Id, r.Name, r.StartLatitude, r.StartLongitude, r.EndLatitude, r.EndLongitude, r.RadiusMeters, r.BothWays, r.Notify, summary);
}

/// <summary>A favourite route as saved or changed.</summary>
/// <param name="Name">What the driver calls it; at most 60 characters.</param>
/// <param name="StartLatitude">Where the route starts.</param>
/// <param name="StartLongitude">Where the route starts.</param>
/// <param name="EndLatitude">Where the route ends.</param>
/// <param name="EndLongitude">Where the route ends.</param>
/// <param name="RadiusMeters">How far from either end a run may start or stop, 50 to 1000; 250 when left out.</param>
/// <param name="BothWays">Whether the way back counts as a run too; true when left out.</param>
/// <param name="Notify">Whether a run of it sends a notification once saved; left out, it stays as it was.</param>
public record FavouriteRouteRequest(
    string? Name, double? StartLatitude, double? StartLongitude, double? EndLatitude, double? EndLongitude,
    int? RadiusMeters = null, bool? BothWays = null, bool? Notify = null);

/// <summary>
/// A favourite route, with what its runs add up to: how long it usually takes, the fastest and
/// slowest run, the usual distance and the day counter over the runs.
/// </summary>
public record FavouriteRouteDto(
    int Id, string Name, double StartLatitude, double StartLongitude, double EndLatitude, double EndLongitude,
    int RadiusMeters, bool BothWays, bool Notify, RouteRunSummary Summary);

/// <summary>A favourite route and every run of it, oldest first.</summary>
public record FavouriteRouteRuns(FavouriteRouteDto Route, IReadOnlyList<TripLogEntry> Runs);
