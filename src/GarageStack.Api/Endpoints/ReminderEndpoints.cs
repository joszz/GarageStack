using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Api.Endpoints;

public static class ReminderEndpoints
{
    public static IEndpointRouteBuilder MapReminderEndpoints(this IEndpointRouteBuilder app)
    {
        // The clock, not request input.
        var clock = app.ServiceProvider.GetRequiredService<TimeProvider>();
        var group = app.MapGroup("/api/vehicles/{vin}/reminders")
            .WithTags("Reminders")
            .RequireAuthorization()
            .ResolvesVehicle();

        group.MapGet("/", async (HttpContext httpContext, IReminderRepository reminders, CancellationToken ct) =>
            Results.Ok((await reminders.ListAsync(httpContext.ResolvedVehicle().Id, ct)).Select(ToDto)))
        .Produces<ReminderDto[]>()
        .WithSummary("List the car's reminders, soonest first");

        group.MapPost("/", async (
            HttpContext httpContext, ReminderRequest req, IReminderRepository reminders, CancellationToken ct) =>
        {
            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);

            var reminder = new Reminder { VehicleId = httpContext.ResolvedVehicle().Id };
            Apply(req, reminder);
            return Results.Ok(ToDto(await reminders.AddAsync(reminder, ct)));
        })
        .Produces<ReminderDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Create a reminder")
        .WithDescription("A notification goes out a week ahead and on the day. With repeatMonths it comes back that many months later once it is done.");

        group.MapPut("/{id:int}", async (
            HttpContext httpContext, int id, ReminderRequest req, IReminderRepository reminders, CancellationToken ct) =>
        {
            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);

            var reminder = await reminders.UpdateAsync(httpContext.ResolvedVehicle().Id, id, r => Apply(req, r), ct);
            return reminder is null ? Results.NotFound() : Results.Ok(ToDto(reminder));
        })
        .Produces<ReminderDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Change a reminder");

        group.MapDelete("/{id:int}", async (
            HttpContext httpContext, int id, IReminderRepository reminders, CancellationToken ct) =>
            await reminders.DeleteAsync(httpContext.ResolvedVehicle().Id, id, ct)
                ? Results.Ok()
                : Results.NotFound())
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Delete a reminder, whether it repeats or not");

        group.MapPost("/{id:int}/done", async (
            HttpContext httpContext, int id, IReminderRepository reminders, CancellationToken ct) =>
        {
            var today = ZoneTime.DateOf(clock.GetUtcNow().UtcDateTime, clock.LocalTimeZone);
            var done = await reminders.CompleteAsync(httpContext.ResolvedVehicle().Id, id, today, ct);
            return done is null
                ? Results.NotFound()
                : Results.Ok(new ReminderDoneDto(done.Next is { } next ? ToDto(next) : null));
        })
        .Produces<ReminderDoneDto>()
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Tick a reminder off: one that repeats moves on to its next day, any other is deleted");

        return app;
    }

    internal static ValidationError? Validate(ReminderRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            return new("reminder.nameRequired", "Name is required");
        if (req.Name.Trim().Length > ReminderLimits.NameMaxLength)
            return new("reminder.nameTooLong", $"Name must be {ReminderLimits.NameMaxLength} characters or fewer");
        if (req.Notes?.Length > ReminderLimits.NotesMaxLength)
            return new("reminder.notesTooLong", $"Notes must be {ReminderLimits.NotesMaxLength} characters or fewer");
        if (req.DueOn < ReminderLimits.Earliest || req.DueOn > ReminderLimits.Latest)
            return new("reminder.dateOutOfRange", $"Date must be between {ReminderLimits.Earliest.Year} and {ReminderLimits.Latest.Year}");
        if (req.RepeatMonths is < 1 or > ReminderLimits.RepeatMonthsMax)
            return new("reminder.repeatOutOfRange", $"Repeat must be between 1 and {ReminderLimits.RepeatMonthsMax} months");
        return null;
    }

    private static void Apply(ReminderRequest req, Reminder reminder)
    {
        reminder.Name = req.Name.Trim();
        reminder.Notes = req.Notes;
        reminder.DueOn = req.DueOn;
        reminder.RepeatMonths = req.RepeatMonths;
    }

    internal static ReminderDto ToDto(Reminder reminder) =>
        new(reminder.Id, reminder.Name, reminder.Notes, reminder.DueOn, reminder.RepeatMonths);
}

/// <summary>A reminder, on a day of the calendar rather than at a moment.</summary>
public record ReminderDto(int Id, string Name, string? Notes, DateOnly DueOn, int? RepeatMonths);

public record ReminderRequest(string Name, string? Notes, DateOnly DueOn, int? RepeatMonths);

/// <summary>A reminder just ticked off.</summary>
/// <param name="Next">The reminder on its next day, or null when it does not repeat and is gone.</param>
public record ReminderDoneDto(ReminderDto? Next);
