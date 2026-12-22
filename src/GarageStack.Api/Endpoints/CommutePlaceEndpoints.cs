using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Services;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// A vehicle's saved places: home, work and other places with a purpose of their own. Every change
/// re-labels the trips nobody chose a purpose for, so the trip log matches the places straight
/// away, past trips included.
/// </summary>
public static class CommutePlaceEndpoints
{
    public static IEndpointRouteBuilder MapCommutePlaceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/vehicles/{vin}/commute-places")
            .WithTags("Commute places")
            .RequireAuthorization()
            .ResolvesVehicle();

        group.MapGet("/", async (HttpContext httpContext, ICommutePlaceRepository places, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            return Results.Ok((await places.ListAsync(vehicle.Id, ct)).Select(ToDto));
        })
        .Produces<CommutePlaceDto[]>()
        .WithSummary("List the vehicle's saved places: home, then work, then other places");

        group.MapPost("/", async (
            HttpContext httpContext, CommutePlaceRequest req, ICommutePlaceRepository places, ITripRepository trips, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);
            if (CheckFits(await places.ListAsync(vehicle.Id, ct), req, current: null) is { } conflict)
                return ApiProblems.BadRequest(conflict);

            var place = new CommutePlace { VehicleId = vehicle.Id };
            Apply(place, req);
            await places.AddAsync(place, ct);

            return Results.Ok(await ChangedAsync(vehicle.Id, place, places, trips, ct));
        })
        .Produces<CommutePlaceChange>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Add a home, work or other place, and label the trips that start or end there");

        group.MapPut("/{id:int}", async (
            HttpContext httpContext, int id, CommutePlaceRequest req, ICommutePlaceRepository places, ITripRepository trips, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);
            var existing = await places.ListAsync(vehicle.Id, ct);
            if (existing.FirstOrDefault(p => p.Id == id) is not { } current) return Results.NotFound();
            if (CheckFits(existing, req, current) is { } conflict) return ApiProblems.BadRequest(conflict);

            var place = await places.UpdateAsync(vehicle.Id, id, p => Apply(p, req), ct);
            return place is null ? Results.NotFound() : Results.Ok(await ChangedAsync(vehicle.Id, place, places, trips, ct));
        })
        .Produces<CommutePlaceChange>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Move, rename, resize or change the purpose of a saved place, and re-label the trips");

        group.MapDelete("/{id:int}", async (
            HttpContext httpContext, int id, ICommutePlaceRepository places, ITripRepository trips, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            return await places.DeleteAsync(vehicle.Id, id, ct)
                ? Results.Ok(await ChangedAsync(vehicle.Id, null, places, trips, ct))
                : Results.NotFound();
        })
        .Produces<CommutePlaceChange>()
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Remove a saved place, and re-label the trips");

        // The clock, not request input.
        var clock = app.ServiceProvider.GetRequiredService<TimeProvider>();
        group.MapGet("/{id:int}/departures", async (
            HttpContext httpContext, int id, string? timeZoneId, ICommutePlaceRepository places, DepartureLookup departures,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            if (timeZoneId is not { Length: > 0 and <= ClimateScheduleLimits.TimeZoneIdMaxLength }
                || !TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone))
                return ApiProblems.BadRequest("commutePlace.timeZoneUnknown",
                    "timeZoneId must be a known IANA time zone, such as Europe/Amsterdam");
            if ((await places.ListAsync(vehicle.Id, ct)).FirstOrDefault(p => p.Id == id) is not { } place)
                return Results.NotFound();

            var usual = await departures.ForPlaceAsync(place, zone, clock.GetUtcNow().UtcDateTime, ct);
            return Results.Ok(new UsualDeparturesDto([.. usual.Times
                .Select(t => new UsualDepartureDto(t.Key == DayOfWeek.Sunday ? 7 : (int)t.Key, TimeOfDayText.ToText(t.Value)))
                .OrderBy(d => d.Day)]));
        })
        .Produces<UsualDeparturesDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("When the car usually leaves a saved place on each weekday, learned from the last eight weeks of trips: the times a climate schedule before the usual departure goes by. A weekday without a routine is left out");

        return app;
    }

    private static async Task<CommutePlaceChange> ChangedAsync(
        int vehicleId, CommutePlace? place, ICommutePlaceRepository places, ITripRepository trips, CancellationToken ct)
    {
        var relabel = await trips.RelabelCommutesAsync(vehicleId, await places.ListAsync(vehicleId, ct), ct);
        return new CommutePlaceChange(place is null ? null : ToDto(place), relabel.Marked, relabel.Cleared);
    }

    internal static ValidationError? Validate(CommutePlaceRequest req)
    {
        if (req.Kind is null)
            return new("commutePlace.kindRequired", "kind is required: home, work or other");
        if (req.Latitude is not { } lat || !double.IsFinite(lat) || lat is < -90 or > 90
            || req.Longitude is not { } lon || !double.IsFinite(lon) || lon is < -180 or > 180)
            return new("commutePlace.invalidPosition", "latitude and longitude are required and must be a position on Earth");
        if (req.RadiusMeters is < CommutePlaceLimits.MinRadiusMeters or > CommutePlaceLimits.MaxRadiusMeters)
            return new("commutePlace.invalidRadius",
                $"radiusMeters must be between {CommutePlaceLimits.MinRadiusMeters} and {CommutePlaceLimits.MaxRadiusMeters}");
        if (req.Label?.Trim().Length > CommutePlaceLimits.LabelMaxLength)
            return new("commutePlace.labelTooLong", $"label may not exceed {CommutePlaceLimits.LabelMaxLength} characters");
        if (req.Kind == CommutePlaceKind.Other)
        {
            // A place of its own is told apart in the list, on a trip and in a notification by its name.
            if (string.IsNullOrWhiteSpace(req.Label))
                return new("commutePlace.labelRequired", "label is required for another place, such as \"Mum's house\"");
            if (req.Purpose is null)
                return new("commutePlace.purposeRequired", "purpose is required for another place: business, commute or private");
        }
        if (req.PlugInBelowPercent is { } percent && !CommutePlaceLimits.IsValidPlugInPercent(percent))
            return new("commutePlace.plugInInvalid",
                $"plugInBelowPercent must be {CommutePlaceLimits.PlugInMinPercent} to {CommutePlaceLimits.PlugInMaxPercent}, in steps of {CommutePlaceLimits.PlugInStepPercent}");
        return null;
    }

    /// <summary>
    /// Whether a new place (<paramref name="current"/> null) or a change to <paramref name="current"/>
    /// fits beside the vehicle's other places: thirty at most, and one home. A trip from home to home
    /// is no commute, so a second home only hides a work place saved as the wrong kind. A car that
    /// has two from before this rule can still edit both.
    /// </summary>
    internal static ValidationError? CheckFits(IReadOnlyList<CommutePlace> existing, CommutePlaceRequest req, CommutePlace? current)
    {
        if (current is null && existing.Count >= CommutePlaceLimits.MaxPerVehicle)
            return new("commutePlace.limitReached",
                $"A vehicle can have at most {CommutePlaceLimits.MaxPerVehicle} places");
        if (req.Kind == CommutePlaceKind.Home && current?.Kind != CommutePlaceKind.Home
            && existing.Any(p => p.Kind == CommutePlaceKind.Home))
            return new("commutePlace.homeExists", "A vehicle has one home: move the existing home instead");
        return null;
    }

    // Only called once Validate has passed.
    private static void Apply(CommutePlace place, CommutePlaceRequest req)
    {
        place.Kind = req.Kind!.Value;
        // Home and work are labelled by the commute rule, so a purpose sent with them is dropped.
        place.Purpose = req.Kind == CommutePlaceKind.Other ? req.Purpose : null;
        place.Label = string.IsNullOrWhiteSpace(req.Label) ? null : req.Label.Trim();
        place.Latitude = req.Latitude!.Value;
        place.Longitude = req.Longitude!.Value;
        place.RadiusMeters = req.RadiusMeters ?? CommutePlaceLimits.DefaultRadiusMeters;
        // Left out, a change keeps the place's choice, and a new place stays quiet.
        if (req.Notify is { } notify) place.Notify = notify;
        place.PlugInBelowPercent = req.PlugInBelowPercent;
    }

    private static CommutePlaceDto ToDto(CommutePlace p) =>
        new(p.Id, p.Kind, p.Label, p.Latitude, p.Longitude, p.RadiusMeters, p.Notify, p.Purpose, p.PlugInBelowPercent);
}

/// <summary>
/// <c>Notify</c>: whether reaching or leaving the place sends a notification; left out, it stays as it was.
/// <c>Purpose</c>: what a trip to or from another place (kind <c>other</c>) is for, required for it and
/// ignored for home and work.
/// <c>PlugInBelowPercent</c>: a car that can charge, left here below this charge level (10 to 100,
/// in steps of 10) without the charger connected, sends a reminder to plug it in; null leaves it off.
/// </summary>
public record CommutePlaceRequest(
    CommutePlaceKind? Kind, string? Label, double? Latitude, double? Longitude, int? RadiusMeters, bool? Notify = null,
    TripPurpose? Purpose = null, int? PlugInBelowPercent = null);

/// <summary><c>Purpose</c> is null for home and work. <c>PlugInBelowPercent</c> is null while the plug-in reminder is off.</summary>
public record CommutePlaceDto(
    int Id, CommutePlaceKind Kind, string? Label, double Latitude, double Longitude, int RadiusMeters, bool Notify,
    TripPurpose? Purpose, int? PlugInBelowPercent = null);

/// <summary>The place as saved (null once removed), and how many trips the change gave an automatic purpose and took it off.</summary>
public record CommutePlaceChange(CommutePlaceDto? Place, int Marked, int Cleared);

/// <summary>The usual departure on one weekday: Day is ISO (Monday 1 to Sunday 7), Time is HH:mm in the zone asked for.</summary>
public record UsualDepartureDto(int Day, string Time);

/// <summary>The weekdays with a routine, Monday first.</summary>
public record UsualDeparturesDto(IReadOnlyList<UsualDepartureDto> Days);
