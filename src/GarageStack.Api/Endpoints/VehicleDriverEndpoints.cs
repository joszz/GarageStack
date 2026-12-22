using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// The people who drive a vehicle, each known by the phones they carry. Every change labels the
/// trips again, so a trip a driver's phone travelled in shows who drove straight away, past trips
/// included.
/// </summary>
public static class VehicleDriverEndpoints
{
    public static IEndpointRouteBuilder MapVehicleDriverEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/vehicles/{vin}/drivers")
            .WithTags("Drivers")
            .RequireAuthorization()
            .ResolvesVehicle();

        group.MapGet("/", async (
            HttpContext httpContext, IVehicleDriverRepository drivers, IPhonePositionRepository positions,
            IPhoneFusionRepository trackers, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            var list = await drivers.ListAsync(vehicle.Id, ct);

            // Every phone a driver can be known by: the app's that sent positions for this car, the
            // Dawarich trackers linked to it, and those already given to a driver.
            var seen = (await positions.ListTrackersAsync(vehicle.Id, ct))
                .ToDictionary(t => t.TrackerId, t => (DateTimeOffset?)t.LastSeenAt, StringComparer.Ordinal);
            foreach (var linked in await trackers.ListAsync(vehicle.Id, ct)) seen.TryAdd(linked.TrackerId, null);
            foreach (var id in list.SelectMany(d => d.TrackerIds)) seen.TryAdd(id, null);

            return Results.Ok(new VehicleDriversDto(
                [.. list.Select(ToDto)],
                [.. seen.Select(p => new DriverPhoneDto(p.Key, p.Value))]));
        })
        .Produces<VehicleDriversDto>()
        .WithSummary("List the vehicle's drivers, and the phones they can be known by: the app's that sent positions in the last 30 days and the linked Dawarich trackers");

        group.MapPost("/", async (
            HttpContext httpContext, VehicleDriverRequest req, IVehicleDriverRepository drivers, ITripRepository trips,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);
            if (CheckFits(await drivers.ListAsync(vehicle.Id, ct), req, current: null) is { } conflict)
                return ApiProblems.BadRequest(conflict);

            var driver = new VehicleDriver { VehicleId = vehicle.Id };
            Apply(driver, req);
            await drivers.AddAsync(driver, ct);
            return Results.Ok(await ChangedAsync(vehicle.Id, driver, drivers, trips, ct));
        })
        .Produces<VehicleDriverChange>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Add a driver with the phones they carry, and label the trips those phones travelled in");

        group.MapPut("/{id:int}", async (
            HttpContext httpContext, int id, VehicleDriverRequest req, IVehicleDriverRepository drivers, ITripRepository trips,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);
            var existing = await drivers.ListAsync(vehicle.Id, ct);
            if (existing.FirstOrDefault(d => d.Id == id) is not { } current) return Results.NotFound();
            if (CheckFits(existing, req, current) is { } conflict) return ApiProblems.BadRequest(conflict);

            var driver = await drivers.UpdateAsync(vehicle.Id, id, d => Apply(d, req), ct);
            return driver is null ? Results.NotFound() : Results.Ok(await ChangedAsync(vehicle.Id, driver, drivers, trips, ct));
        })
        .Produces<VehicleDriverChange>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Rename a driver or change their phones, and label the trips again");

        group.MapDelete("/{id:int}", async (
            HttpContext httpContext, int id, IVehicleDriverRepository drivers, ITripRepository trips, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            return await drivers.DeleteAsync(vehicle.Id, id, ct)
                ? Results.Ok(await ChangedAsync(vehicle.Id, null, drivers, trips, ct))
                : Results.NotFound();
        })
        .Produces<VehicleDriverChange>()
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Remove a driver; the trips they drove are labelled again by the phones on board");

        return app;
    }

    private static async Task<VehicleDriverChange> ChangedAsync(
        int vehicleId, VehicleDriver? driver, IVehicleDriverRepository drivers, ITripRepository trips, CancellationToken ct)
    {
        var relabelled = await trips.RelabelDriversAsync(vehicleId, await drivers.ListAsync(vehicleId, ct), ct);
        return new VehicleDriverChange(driver is null ? null : ToDto(driver), relabelled);
    }

    internal static ValidationError? Validate(VehicleDriverRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            return new("driver.nameRequired", "name is required");
        if (req.Name.Trim().Length > VehicleDriver.NameMaxLength)
            return new("driver.nameTooLong", $"name may not exceed {VehicleDriver.NameMaxLength} characters");
        var phones = req.TrackerIds ?? [];
        if (phones.Count > VehicleDriver.MaxPhones)
            return new("driver.tooManyPhones", $"trackerIds may hold at most {VehicleDriver.MaxPhones} phones");
        if (phones.Any(p => string.IsNullOrWhiteSpace(p) || p != p.Trim() || p.Length > VehiclePhoneTracker.MaxTrackerLength))
            return new("driver.phoneInvalid",
                $"each tracker id must be non-blank, without surrounding spaces and at most {VehiclePhoneTracker.MaxTrackerLength} characters");
        if (phones.Distinct(StringComparer.Ordinal).Count() != phones.Count)
            return new("driver.phoneInvalid", "a tracker id may be listed once");
        return null;
    }

    /// <summary>
    /// Whether a new driver (<paramref name="current"/> null) or a change to <paramref name="current"/>
    /// fits beside the vehicle's other drivers: ten at most, each named once, and a phone carried by
    /// one of them only, or its trips could not say who drove.
    /// </summary>
    internal static ValidationError? CheckFits(IReadOnlyList<VehicleDriver> existing, VehicleDriverRequest req, VehicleDriver? current)
    {
        if (current is null && existing.Count >= VehicleDriver.MaxPerVehicle)
            return new("driver.limitReached", $"A vehicle can have at most {VehicleDriver.MaxPerVehicle} drivers");
        var others = existing.Where(d => d.Id != current?.Id).ToList();
        var name = req.Name!.Trim();
        if (others.Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)))
            return new("driver.nameTaken", "Another driver of this vehicle has that name");
        if ((req.TrackerIds ?? []).Any(p => others.Any(d => d.TrackerIds.Contains(p))))
            return new("driver.phoneTaken", "Another driver of this vehicle carries one of these phones");
        return null;
    }

    // Only called once Validate has passed.
    private static void Apply(VehicleDriver driver, VehicleDriverRequest req)
    {
        driver.Name = req.Name!.Trim();
        driver.TrackerIds = [.. req.TrackerIds ?? []];
    }

    private static VehicleDriverDto ToDto(VehicleDriver d) => new(d.Id, d.Name, d.TrackerIds);
}

/// <summary>
/// <c>TrackerIds</c>: the phones they carry, as the drivers list names them: a Dawarich tracker's id,
/// or <c>app:</c> and the id the installed app made for itself. Left out, they carry none.
/// </summary>
public record VehicleDriverRequest(string? Name, IReadOnlyList<string>? TrackerIds = null);

public record VehicleDriverDto(int Id, string Name, IReadOnlyList<string> TrackerIds);

/// <summary>A phone a driver can be known by; <c>LastSeenAt</c> is when the app last sent a position from it, null for a Dawarich tracker.</summary>
public record DriverPhoneDto(string TrackerId, DateTimeOffset? LastSeenAt);

/// <summary>The drivers in the order they were added, and the phones they can be known by, the most recently seen first.</summary>
public record VehicleDriversDto(IReadOnlyList<VehicleDriverDto> Drivers, IReadOnlyList<DriverPhoneDto> Phones);

/// <summary>The driver as saved (null once removed), and how many trips the change labelled again.</summary>
public record VehicleDriverChange(VehicleDriverDto? Driver, int Relabelled);
