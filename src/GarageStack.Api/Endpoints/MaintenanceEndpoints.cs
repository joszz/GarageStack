using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Api.Endpoints;

public static class MaintenanceEndpoints
{
    public static IEndpointRouteBuilder MapMaintenanceEndpoints(this IEndpointRouteBuilder app)
    {
        // The clock, not request input.
        var clock = app.ServiceProvider.GetRequiredService<TimeProvider>();
        var group = app.MapGroup("/api/vehicles/{vin}/maintenance")
            .WithTags("Maintenance")
            .RequireAuthorization()
            .ResolvesVehicle();

        group.MapGet("/", async (
            HttpContext httpContext, IMaintenanceRepository maintenance, ITelemetryRepository telemetry, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            var items = await maintenance.ListAsync(vehicle.Id, ct);
            var now = clock.GetUtcNow().UtcDateTime;
            var use = await CarUse.ReadAsync(telemetry, vehicle.Id, now, ct);

            return Results.Ok(items.Select(m => ToDto(m, use, now)));
        })
        .Produces<MaintenanceItemDto[]>()
        .WithSummary("List maintenance items with computed due status")
        .WithDescription("expectedDueDate is around when an item due by distance comes due, at the pace the car was driven over the last 90 days. Null without a distance interval, with less than two weeks of readings, or more than five years ahead.");

        group.MapPost("/", async (
            HttpContext httpContext, CreateMaintenanceItemRequest req,
            IMaintenanceRepository maintenance, ITelemetryRepository telemetry, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if ((ValidateItem(req.Name, req.Notes, req.IntervalKm, req.IntervalMonths)
                    ?? ValidateService(req.LastServiceDate, req.LastServiceOdometerKm, clock.GetUtcNow().UtcDateTime)) is { } error)
                return ApiProblems.BadRequest(error);

            var item = await maintenance.AddAsync(NewItem(vehicle.Id, req), ct);

            return Results.Ok(await ToDtoAsync(item, telemetry, clock.GetUtcNow().UtcDateTime, ct));
        })
        .Produces<MaintenanceItemDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Create a maintenance item");

        group.MapPut("/{id:int}", async (
            HttpContext httpContext, int id, UpdateMaintenanceItemRequest req,
            IMaintenanceRepository maintenance, ITelemetryRepository telemetry, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (ValidateItem(req.Name, req.Notes, req.IntervalKm, req.IntervalMonths) is { } error)
                return ApiProblems.BadRequest(error);

            var item = await maintenance.UpdateAsync(vehicle.Id, id, item =>
            {
                item.Name = req.Name.Trim();
                item.Notes = req.Notes;
                item.IntervalKm = req.IntervalKm;
                item.IntervalMonths = req.IntervalMonths;
            }, ct);
            if (item is null) return Results.NotFound();

            return Results.Ok(await ToDtoAsync(item, telemetry, clock.GetUtcNow().UtcDateTime, ct));
        })
        .Produces<MaintenanceItemDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Update a maintenance item's name, notes and intervals");

        group.MapDelete("/{id:int}", async (
            HttpContext httpContext, int id, IMaintenanceRepository maintenance, CancellationToken ct) =>
            await maintenance.DeleteAsync(httpContext.ResolvedVehicle().Id, id, ct)
                ? Results.Ok()
                : Results.NotFound())
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Delete a maintenance item and its service history");

        group.MapGet("/{id:int}/log", async (
            HttpContext httpContext, int id, IMaintenanceRepository maintenance, CancellationToken ct) =>
        {
            var entries = await maintenance.GetLogAsync(httpContext.ResolvedVehicle().Id, id, ct);
            return entries is null
                ? Results.NotFound()
                : Results.Ok(entries.Select(ToDto));
        })
        .Produces<MaintenanceLogEntryDto[]>()
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("List service history for a maintenance item, newest first");

        group.MapPost("/{id:int}/log", async (
            HttpContext httpContext, int id, LogMaintenanceServiceRequest req,
            IMaintenanceRepository maintenance, ITelemetryRepository telemetry, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            if (ValidateLogEntry(req.PerformedAt, req.OdometerKm, req.Notes, req.Cost, clock.GetUtcNow().UtcDateTime) is { } error)
                return ApiProblems.BadRequest(error);

            var logged = await maintenance.LogServiceAsync(vehicle.Id, id, NewLogEntry(req), ct);
            if (logged is null) return Results.NotFound();

            return Results.Ok(new LogMaintenanceServiceResponse(await ToDtoAsync(logged.Item, telemetry, clock.GetUtcNow().UtcDateTime, ct), ToDto(logged.Entry)));
        })
        .Produces<LogMaintenanceServiceResponse>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Log a completed service, updating the item's baseline");

        group.MapDelete("/{id:int}/log/{logId:int}", async (
            HttpContext httpContext, int id, int logId,
            IMaintenanceRepository maintenance, ITelemetryRepository telemetry, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            var item = await maintenance.DeleteLogEntryAsync(vehicle.Id, id, logId, ct);
            if (item is null) return Results.NotFound();

            return Results.Ok(await ToDtoAsync(item, telemetry, clock.GetUtcNow().UtcDateTime, ct));
        })
        .Produces<MaintenanceItemDto>()
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Remove a service log entry, recomputing the item's baseline");

        group.MapGet("/costs", async (
            HttpContext httpContext, IMaintenanceRepository maintenance, CancellationToken ct) =>
        {
            var costs = await maintenance.ListCostsAsync(httpContext.ResolvedVehicle().Id, ct);
            return Results.Ok(costs.Select(c => new MaintenanceCostDto(c.MaintenanceItemId, c.ItemName, c.PerformedAt, c.Cost)));
        })
        .Produces<MaintenanceCostDto[]>()
        .WithSummary("List every service with a cost, latest first")
        .WithDescription("For the totals per year: the frontend adds them up by the day of the service and shows them in the currency it is set to. A service logged without a cost is left out.");

        return app;
    }

    internal static ValidationError? ValidateItem(string name, string? notes, double? intervalKm, int? intervalMonths)
    {
        if (string.IsNullOrWhiteSpace(name))
            return new("maintenance.nameRequired", "Name is required");
        if (name.Trim().Length > MaintenanceLimits.NameMaxLength)
            return new("maintenance.nameTooLong", $"Name must be {MaintenanceLimits.NameMaxLength} characters or fewer");
        if (NotesError(notes) is { } notesError)
            return notesError;
        if (intervalKm is null && intervalMonths is null)
            return new("maintenance.intervalRequired", "Set at least one of the distance or time interval");
        if (intervalKm is not null and (<= 0 or > 1_000_000))
            return new("maintenance.intervalKmOutOfRange", "Distance interval must be between 1 and 1,000,000 km");
        if (intervalMonths is not null and (<= 0 or > 120))
            return new("maintenance.intervalMonthsOutOfRange", "Time interval must be between 1 and 120 months");
        return null;
    }

    internal static MaintenanceItem NewItem(int vehicleId, CreateMaintenanceItemRequest req) => new()
    {
        VehicleId = vehicleId,
        Name = req.Name.Trim(),
        Notes = req.Notes,
        IntervalKm = req.IntervalKm,
        IntervalMonths = req.IntervalMonths,
        LastServiceDate = req.LastServiceDate is { } date ? AsUtc(date) : null,
        LastServiceOdometerKm = req.LastServiceOdometerKm,
    };

    internal static MaintenanceLogEntry NewLogEntry(LogMaintenanceServiceRequest req) => new()
    {
        PerformedAt = AsUtc(req.PerformedAt),
        OdometerKm = req.OdometerKm,
        Notes = req.Notes,
        Cost = req.Cost,
    };

    // The page sends a day ("2026-12-24"), which reads as a time without a zone. PostgreSQL refuses
    // one of those, so the day is kept as its midnight in UTC, as a tyre change's is.
    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();

    internal static ValidationError? ValidateLogEntry(DateTime performedAt, double? odometerKm, string? notes, decimal? cost, DateTime now) =>
        ValidateService(performedAt, odometerKm, now) ?? NotesError(notes) ?? CostError(cost);

    // Cents at most, as the column keeps them: a third decimal would be rounded away unseen.
    private static ValidationError? CostError(decimal? cost) =>
        cost is { } c && (c < 0 || c > MaintenanceLimits.CostMax || decimal.Round(c, 2) != c)
            ? new("maintenance.costOutOfRange", $"Cost must be between 0 and {MaintenanceLimits.CostMax:N0}, in cents at most")
            : null;

    /// <summary>
    /// A service as a log entry records it, or as the last service a new item starts from: not in
    /// the future, and not at a negative odometer reading.
    /// </summary>
    internal static ValidationError? ValidateService(DateTime? performedAt, double? odometerKm, DateTime now)
    {
        if (performedAt > now.AddDays(1))
            return new("maintenance.serviceDateInFuture", "Service date cannot be in the future");
        if (odometerKm is < 0)
            return new("maintenance.odometerNegative", "Odometer reading cannot be negative");
        return null;
    }

    // Longer notes than the column holds would fail the insert with a 500.
    private static ValidationError? NotesError(string? notes) =>
        notes is not null && notes.Length > MaintenanceLimits.NotesMaxLength
            ? new("maintenance.notesTooLong", $"Notes must be {MaintenanceLimits.NotesMaxLength} characters or fewer")
            : null;

    private static MaintenanceLogEntryDto ToDto(MaintenanceLogEntry entry) =>
        new(entry.Id, entry.MaintenanceItemId, entry.PerformedAt, entry.OdometerKm, entry.Notes, entry.Cost, entry.CreatedAt);

    // An item as it stands now: due against the car's current odometer reading and driving pace.
    private static async Task<MaintenanceItemDto> ToDtoAsync(
        MaintenanceItem item, ITelemetryRepository telemetry, DateTime now, CancellationToken ct) =>
        ToDto(item, await CarUse.ReadAsync(telemetry, item.VehicleId, now, ct), now);

    internal static MaintenanceItemDto ToDto(MaintenanceItem item, CarUse use, DateTime now)
    {
        var result = MaintenanceDueCalculator.Calculate(
            item.IntervalKm, item.IntervalMonths,
            item.LastServiceDate, item.LastServiceOdometerKm,
            use.OdometerKm, now);

        var status = result.Status.ApiName();

        return new MaintenanceItemDto(
            item.Id, item.VehicleId, item.Name, item.Notes,
            item.IntervalKm, item.IntervalMonths,
            item.LastServiceDate, item.LastServiceOdometerKm,
            status, result.NextDueDate, result.NextDueOdometerKm,
            result.DaysRemaining, result.KmRemaining, item.CreatedAt,
            DrivingPace.DayReached(result.KmRemaining, use.KmPerDay, now));
    }
}

/// <summary>What a car's items are due against: its odometer now, and how far it is driven a day.</summary>
internal sealed record CarUse(double? OdometerKm, double? KmPerDay)
{
    public static async Task<CarUse> ReadAsync(
        ITelemetryRepository telemetry, int vehicleId, DateTime now, CancellationToken ct)
    {
        var odometerKm = await telemetry.GetOdometerAtAsync(vehicleId, now, ct);
        var first = await telemetry.GetFirstOdometerSinceAsync(vehicleId, now - DrivingPace.Window, ct);
        return new CarUse(odometerKm, DrivingPace.KmPerDay(first, odometerKm, now));
    }
}

public record MaintenanceItemDto(
    int Id, int VehicleId, string Name, string? Notes,
    double? IntervalKm, int? IntervalMonths,
    DateTime? LastServiceDate, double? LastServiceOdometerKm,
    string DueStatus, DateTime? NextDueDate, double? NextDueOdometerKm,
    int? DaysRemaining, double? KmRemaining, DateTime CreatedAt, DateOnly? ExpectedDueDate);

public record CreateMaintenanceItemRequest(
    string Name, string? Notes, double? IntervalKm, int? IntervalMonths,
    DateTime? LastServiceDate, double? LastServiceOdometerKm);

public record UpdateMaintenanceItemRequest(string Name, string? Notes, double? IntervalKm, int? IntervalMonths);

public record LogMaintenanceServiceRequest(DateTime PerformedAt, double? OdometerKm, string? Notes, decimal? Cost = null);

public record MaintenanceLogEntryDto(int Id, int MaintenanceItemId, DateTime PerformedAt, double? OdometerKm, string? Notes, decimal? Cost, DateTime CreatedAt);

/// <summary>What one service cost, with the item's name so a list of costs needs no second lookup.</summary>
public record MaintenanceCostDto(int MaintenanceItemId, string ItemName, DateTime PerformedAt, decimal Cost);

public record LogMaintenanceServiceResponse(MaintenanceItemDto Item, MaintenanceLogEntryDto LogEntry);
