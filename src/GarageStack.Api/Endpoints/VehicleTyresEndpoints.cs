using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// The tyres on a car, for the tyre season reminder: which set is on, and the maintenance item a
/// swap is logged under. The reminder's button says a set was fitted, which logs the swap.
/// </summary>
public static class VehicleTyresEndpoints
{
    public static IEndpointRouteBuilder MapVehicleTyresEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/vehicles/{vin}/tyre-set")
            .WithTags("Tyre sets")
            .RequireAuthorization()
            .ResolvesVehicle();

        group.MapGet("/", async (HttpContext httpContext, IVehicleTyresRepository tyres, CancellationToken ct) =>
            Results.Ok(ToDto(await tyres.GetAsync(httpContext.ResolvedVehicle().Id, ct))))
        .Produces<VehicleTyresDto>()
        .WithSummary("Which tyres are on the car, since when, and the maintenance item a swap is logged under");

        group.MapPut("/", async (
            HttpContext httpContext, VehicleTyresRequest req, IVehicleTyresRepository tyres, IMaintenanceRepository maintenance,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            if (ParseSet(req.Fitted, allowAllSeason: true) is not { } fitted)
                return ApiProblems.BadRequest(FittedInvalid);
            if (req.LogItemId is { } itemId && (await maintenance.ListAsync(vehicle.Id, ct)).All(i => i.Id != itemId))
                return ApiProblems.BadRequest("tyres.logItemUnknown", "logItemId is not a maintenance item of this vehicle");

            var saved = await tyres.SaveAsync(vehicle.Id, t =>
            {
                t.Fitted = fitted.Set;
                t.LogItemId = req.LogItemId;
            }, ct);
            return Results.Ok(ToDto(saved));
        })
        .Produces<VehicleTyresDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Set which tyres are on the car (summer, winter, all-season or null for unknown) and the maintenance item to log swaps under");

        group.MapPost("/fitted", async (
            HttpContext httpContext, TyresFittedRequest req, IVehicleTyresRepository tyres, IMaintenanceRepository maintenance,
            ITelemetryRepository telemetry, TimeProvider clock, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            if (ParseSet(req.Fitted, allowAllSeason: false) is not { Set: { } set })
                return ApiProblems.BadRequest(FittedInvalid);

            var now = clock.GetUtcNow().UtcDateTime;
            var saved = await tyres.SaveAsync(vehicle.Id, t =>
            {
                t.Fitted = set;
                t.FittedAt = now;
            }, ct);
            if (saved.LogItemId is { } itemId)
            {
                // Logged on the server's day, at the odometer the car last reported, as the
                // maintenance reminder's own button logs a service.
                var odometer = (await telemetry.GetMergedLatestAsync(vehicle.Id, ct))?.OdometerKm;
                var day = ZoneTime.DateOf(now, clock.LocalTimeZone).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                await maintenance.LogServiceAsync(vehicle.Id, itemId,
                    new MaintenanceLogEntry { PerformedAt = day, OdometerKm = odometer }, ct);
            }
            return Results.Ok(ToDto(saved));
        })
        .Produces<VehicleTyresDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Say summer or winter tyres were just fitted, as the tyre season reminder's button does, logging the swap under the chosen maintenance item");

        return app;
    }

    private static readonly ValidationError FittedInvalid =
        new("tyres.fittedInvalid", "fitted must be summer or winter, or all-season or null where the set is chosen in the settings");

    // The set a request names, wrapped so null (unknown) tells apart from a name that is no set.
    private static (TyreSet? Set, bool Ok)? ParseSet(string? name, bool allowAllSeason) => name switch
    {
        null when allowAllSeason => (null, true),
        "summer" => (TyreSet.Summer, true),
        "winter" => (TyreSet.Winter, true),
        "all-season" when allowAllSeason => (TyreSet.AllSeason, true),
        _ => null,
    };

    private static VehicleTyresDto ToDto(VehicleTyres tyres) => new(VehicleTyres.NameOf(tyres.Fitted), tyres.FittedAt, tyres.LogItemId);
}

/// <param name="Fitted">summer, winter, all-season, or null when unknown.</param>
/// <param name="LogItemId">The car's maintenance item a swap is logged under, or null to log nothing.</param>
public record VehicleTyresRequest(string? Fitted, int? LogItemId);

/// <param name="Fitted">summer or winter.</param>
public record TyresFittedRequest(string? Fitted);

/// <param name="Fitted">summer, winter, all-season, or null when unknown.</param>
/// <param name="FittedAt">When the reminder's button said the set was fitted; null when set in the settings only.</param>
/// <param name="LogItemId">The maintenance item a swap is logged under, or null.</param>
public record VehicleTyresDto(string? Fitted, DateTime? FittedAt, int? LogItemId);
