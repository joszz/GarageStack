using GarageStack.Api.Services;
using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Api.Endpoints;

public static class TripEndpoints
{
    /// <summary>How many trips one purpose change may cover: a year of daily driving, with room to spare.</summary>
    internal const int MaxTripsPerPurposeChange = 1000;

    public static IEndpointRouteBuilder MapTripEndpoints(this IEndpointRouteBuilder app)
    {
        // The clock, not request input.
        var clock = app.ServiceProvider.GetRequiredService<TimeProvider>();
        var group = app.MapGroup("/api/vehicles/{vin}/trips")
            .WithTags("Trips")
            .RequireAuthorization()
            .ResolvesVehicle();

        group.MapGet("/", async (
            HttpContext httpContext,
            ITripRepository trips,
            DateTimeOffset? from,
            DateTimeOffset? to,
            bool? points,
            string? format,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            var compact = format == "compact";
            if (format is not null && !compact)
                return ApiProblems.BadRequest("trip.unknownFormat", "format must be compact, or left out for the plain format");

            // Without their fixes a trip is one small row, so the statistics page can ask for years;
            // with them (the map) a period stays at most 90 days.
            var summariesOnly = points == false;
            var rangeError = DateRange.TryResolve(from, to, TimeSpan.FromDays(30),
                summariesOnly ? DateRange.LongestStatisticsSpan : TimeSpan.FromDays(90), clock.GetUtcNow().UtcDateTime, out var start, out var end);
            if (rangeError is not null) return rangeError;

            if (summariesOnly) return Results.Ok(await trips.GetSummariesAsync(vehicle.Id, start, end, ct));

            var found = await trips.GetTripsAsync(vehicle.Id, start, end, ct);
            return compact ? Results.Ok(found.Select(t => t.ToCompact()).ToList()) : Results.Ok(found);
        })
        .ProducesOneOf(typeof(TripDto[]), typeof(TripSummaryDto[]), typeof(CompactTripDto[]))
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Get trip history (saved trips, then the ones not saved yet, including the trip being driven); points=false leaves out the fixes, format=compact packs them into a polyline and two arrays");

        // The dashboard shows one trip, so it asks for that one rather than a period of them.
        group.MapGet("/latest", async (HttpContext httpContext, ITripRepository trips, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            var latest = await trips.GetLatestAsync(vehicle.Id, clock.GetUtcNow().UtcDateTime, ct);
            return latest is null ? Results.NoContent() : Results.Ok(latest);
        })
        .Produces<TripDto>()
        .Produces(StatusCodes.Status204NoContent)
        .WithSummary("Get the newest trip: the one being driven, or else the last one driven");

        // Without the fixes, so a whole year fits in one answer.
        group.MapGet("/log", async (
            HttpContext httpContext,
            ITripRepository trips,
            DateTimeOffset? from,
            DateTimeOffset? to,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            var rangeError = DateRange.TryResolve(from, to, TimeSpan.FromDays(31), TimeSpan.FromDays(366), clock.GetUtcNow().UtcDateTime, out var start, out var end);
            if (rangeError is not null) return rangeError;

            return Results.Ok(await trips.GetLogAsync(vehicle.Id, start, end, ct));
        })
        .Produces<TripLogEntry[]>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Get the trip log: saved trips with their purpose, notes, odometer and battery readings, and addresses");

        group.MapPut("/{id:long}", async (
            HttpContext httpContext,
            long id,
            TripLogUpdateRequest req,
            ITripRepository trips,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            var notes = NormalizeNotes(req.Notes);
            if (notes is { Length: > Trip.NotesMaxLength })
                return ApiProblems.BadRequest("trip.notesTooLong", $"Notes must be {Trip.NotesMaxLength} characters or fewer");

            var entry = await trips.SetPurposeAndNotesAsync(vehicle.Id, id, req.Purpose, notes, ct);
            return entry is null ? Results.NotFound() : Results.Ok(entry);
        })
        .Produces<TripLogEntry>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Record what a trip was for, and any notes");

        group.MapPost("/purpose", async (
            HttpContext httpContext,
            TripPurposeRequest req,
            ITripRepository trips,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (req.Ids is not { Count: > 0 })
                return ApiProblems.BadRequest("trip.idsRequired", "ids must contain at least one trip");
            if (req.Ids.Count > MaxTripsPerPurposeChange)
                return ApiProblems.BadRequest("trip.tooManyIds", $"ids may not exceed {MaxTripsPerPurposeChange} trips");

            var changed = await trips.SetPurposeAsync(vehicle.Id, req.Ids, req.Purpose, ct);
            return Results.Ok(new TripPurposeResult(changed));
        })
        .Produces<TripPurposeResult>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Set the purpose of several trips at once, leaving their notes alone");

        group.MapPut("/{id:long}/hidden", async (
            HttpContext httpContext,
            long id,
            TripHiddenRequest req,
            ITripRepository trips,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (req.Hidden is not { } hidden)
                return ApiProblems.BadRequest("trip.hiddenRequired", "hidden is required: true or false");

            var entry = await trips.SetHiddenAsync(vehicle.Id, id, hidden, ct);
            return entry is null ? Results.NotFound() : Results.Ok(entry);
        })
        .Produces<TripLogEntry>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Hide a trip from the map, the statistics, the dashboard and the trip log's totals, or show it again");

        group.MapPut("/{id:long}/favourite", async (
            HttpContext httpContext,
            long id,
            TripFavouriteRequest req,
            ITripRepository trips,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (req.Favourite is not { } favourite)
                return ApiProblems.BadRequest("trip.favouriteRequired", "favourite is required: true or false");

            var entry = await trips.SetFavouriteAsync(vehicle.Id, id, favourite, ct);
            return entry is null ? Results.NotFound() : Results.Ok(entry);
        })
        .Produces<TripLogEntry>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Star a trip as a favourite, or take the star off again");

        group.MapPut("/{id:long}/driver", async (
            HttpContext httpContext,
            long id,
            TripDriverRequest req,
            ITripRepository trips,
            IVehicleDriverRepository drivers,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (req.DriverId is { } driverId && (await drivers.ListAsync(vehicle.Id, ct)).All(d => d.Id != driverId))
                return ApiProblems.BadRequest("trip.driverUnknown", "driverId must be one of this vehicle's drivers, or null");

            var entry = await trips.SetDriverAsync(vehicle.Id, id, req.DriverId, ct);
            return entry is null ? Results.NotFound() : Results.Ok(entry);
        })
        .Produces<TripLogEntry>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Record who drove a trip; null hands it back to the phones that travelled in it");

        group.MapPost("/{id:long}/merge-next", async (
            HttpContext httpContext,
            long id,
            ITripRepository trips,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            var result = await trips.MergeWithNextAsync(vehicle.Id, id, ct);
            return result.Outcome switch
            {
                TripMergeOutcome.Merged => Results.Ok(result.Merged),
                TripMergeOutcome.NoNextTrip => ApiProblems.Problem(StatusCodes.Status409Conflict, "trip.noNextTrip",
                    "No saved trip follows this one yet"),
                TripMergeOutcome.Unreadable => ApiProblems.Problem(StatusCodes.Status409Conflict, "trip.unreadable",
                    "The fixes of one of the two trips cannot be read"),
                TripMergeOutcome.Conflict => Changed(),
                _ => Results.NotFound(),
            };
        })
        .Produces<TripLogEntry>()
        .ProducesProblem(StatusCodes.Status409Conflict)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Join a trip with the saved trip after it, such as two trips a fuel stop split");

        group.MapPost("/{id:long}/unjoin", async (
            HttpContext httpContext,
            long id,
            ITripRepository trips,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            var result = await trips.UnjoinAsync(vehicle.Id, id, ct);
            return result.Outcome switch
            {
                TripUnjoinOutcome.Unjoined => Results.Ok(result.Trips),
                TripUnjoinOutcome.NotJoined => ApiProblems.Problem(StatusCodes.Status409Conflict, "trip.notJoined",
                    "This trip was not joined, or was joined before a join could be undone"),
                TripUnjoinOutcome.Unreadable => ApiProblems.Problem(StatusCodes.Status409Conflict, "trip.joinUnreadable",
                    "What this trip was joined from cannot be read"),
                TripUnjoinOutcome.Overlaps => ApiProblems.Problem(StatusCodes.Status409Conflict, "trip.unjoinOverlaps",
                    "Another trip now runs into the time of one of the two trips; change that trip first"),
                TripUnjoinOutcome.Conflict => Changed(),
                _ => Results.NotFound(),
            };
        })
        .Produces<TripLogEntry[]>()
        .ProducesProblem(StatusCodes.Status409Conflict)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Undo a join: put back the two trips as they were just before it, oldest first")
        .WithDescription("Changes made to the joined trip since the join are lost. Joins undo one at a time, the last first.");

        // Read from the telemetry rather than kept with the trip, so a trip saved before this
        // existed has its profile too, and the route editor never has to keep heights in step.
        group.MapGet("/{id:long}/elevation", async (
            HttpContext httpContext,
            long id,
            ITripRepository trips,
            ITelemetryRepository telemetry,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            if ((await trips.GetLogEntriesAsync(vehicle.Id, [id], ct)).SingleOrDefault() is not { } trip)
                return Results.NotFound();
            var readings = await telemetry.GetElevationsAsync(vehicle.Id, trip.StartedAt, trip.EndedAt, ct);
            return Results.Ok(readings);
        })
        .Produces<ElevationReading[]>()
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Get the height the car's GPS reported during a saved trip, for its elevation profile")
        .WithDescription($"In metres above sea level, oldest first, at most {ElevationReading.MaxReadings} readings. Readings no road could be at, which a GPS without a fix sends, are left out. Empty when the car reports no height.");

        group.MapGet("/{id:long}/editor", async (
            HttpContext httpContext,
            long id,
            ITripRepository trips,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            return EditResult(await trips.GetEditorAsync(vehicle.Id, id, ct));
        })
        .ProducesTripEdit()
        .WithSummary("Get what the route editor needs for a saved trip: its points, the points as recorded, and where the car stood before and after it");

        // The whole route at once, so a save is one step to undo, and the server decides which
        // points are the car's own: any point that is not one it recorded counts as placed by hand.
        group.MapPut("/{id:long}/points", async (
            HttpContext httpContext,
            long id,
            TripPointsRequest req,
            ITripRepository trips,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            return EditResult(await trips.SetPointsAsync(vehicle.Id, id, req.Points, ct));
        })
        .ProducesTripEdit()
        .WithSummary("Replace a saved trip's route; its distance, ends and speed figures follow, the odometer readings stay");

        group.MapPost("/{id:long}/points/reset", async (
            HttpContext httpContext,
            long id,
            ITripRepository trips,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            return EditResult(await trips.ResetPointsAsync(vehicle.Id, id, ct));
        })
        .ProducesTripEdit()
        .WithSummary("Put a saved trip's route back as it was recorded");

        // POST for the same reason as the map's reverse geocoding: a batch of ids, and a lookup
        // that may call upstream. The addresses found are kept on the trips.
        group.MapPost("/places", async (
            HttpContext httpContext,
            TripPlacesRequest req,
            TripPlaceService places,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (req.Ids is not { Count: > 0 })
                return ApiProblems.BadRequest("trip.idsRequired", "ids must contain at least one trip");
            if (req.Ids.Count > TripPlaceService.MaxTripsPerRequest)
                return ApiProblems.BadRequest("trip.tooManyIds", $"ids may not exceed {TripPlaceService.MaxTripsPerRequest} trips");

            try
            {
                return Results.Ok(await places.ResolveAsync(
                    vehicle.Id, req.Ids, GeocodeDefaults.NormalizeLanguage(req.Language), ct));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // The browser left the page; nothing is waiting for the answer.
                return Results.Ok(new TripPlacesResult([], Available: true, HasMore: true));
            }
        })
        .Produces<TripPlacesResult>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Look up the addresses at either end of trips, keeping them on the trips for good");

        return app;
    }

    // What EditResult answers, for the API reference.
    private static RouteHandlerBuilder ProducesTripEdit(this RouteHandlerBuilder builder) =>
        builder
            .Produces<TripEditor>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status404NotFound);

    private static IResult EditResult(TripEditResult result) => result.Outcome switch
    {
        TripEditOutcome.Ok => Results.Ok(result.Editor),
        TripEditOutcome.Invalid => ApiProblems.BadRequest(result.Problem!.Code, result.Problem.Message),
        TripEditOutcome.Unreadable => ApiProblems.Problem(StatusCodes.Status409Conflict, "trip.routeUnreadable",
            "The trip's points cannot be read"),
        TripEditOutcome.Conflict => Changed(),
        _ => Results.NotFound(),
    };

    private static IResult Changed() =>
        ApiProblems.Problem(StatusCodes.Status409Conflict, ChangedCode,
            "The trip changed while it was being edited; nothing was saved. Load it again and repeat the change.");

    public const string ChangedCode = "trip.changed";

    // Blank notes are no notes, so clearing the field in the browser clears it in the log.
    internal static string? NormalizeNotes(string? notes) =>
        string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
}

public record TripLogUpdateRequest(TripPurpose? Purpose, string? Notes);

public record TripPurposeRequest(IReadOnlyList<long>? Ids, TripPurpose? Purpose);

public record TripPurposeResult(int Changed);

public record TripHiddenRequest(bool? Hidden);

public record TripFavouriteRequest(bool? Favourite);

/// <summary><c>DriverId</c>: one of the vehicle's drivers, or null to let the phones on board say.</summary>
public record TripDriverRequest(int? DriverId);

public record TripPlacesRequest(IReadOnlyList<long>? Ids, string? Language);

public record TripPointsRequest(IReadOnlyList<TripPointInput>? Points);
