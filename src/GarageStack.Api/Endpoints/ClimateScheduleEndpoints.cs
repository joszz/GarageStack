using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Services;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// The climate schedules of a vehicle. The API only keeps them; the Worker runs them when due
/// (ClimateScheduleService), from the next run computed here on every save. A schedule that
/// starts before the usual departure from a place has its next run worked out from the car's
/// recent trips (DepartureLookup).
/// </summary>
public static class ClimateScheduleEndpoints
{

    public static IEndpointRouteBuilder MapClimateScheduleEndpoints(this IEndpointRouteBuilder app)
    {
        // The clock, not request input.
        var clock = app.ServiceProvider.GetRequiredService<TimeProvider>();
        var group = app.MapGroup("/api/vehicles/{vin}/climate-schedules")
            .WithTags("Climate schedules")
            .RequireAuthorization()
            .ResolvesVehicle();

        group.MapGet("/", async (HttpContext httpContext, IClimateScheduleRepository schedules, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            var all = await schedules.ListAsync(vehicle.Id, ct);
            return Results.Ok(all.Select(ToDto));
        })
        .Produces<ClimateScheduleDto[]>()
        .WithSummary("List climate schedules, earliest time of day first");

        group.MapPost("/", async (
            HttpContext httpContext, ClimateScheduleRequest req, IClimateScheduleRepository schedules,
            ICommutePlaceRepository places, DepartureLookup departures, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            var (valid, error) = Validate(req);
            if (error is not null) return ApiProblems.BadRequest(error);
            if (await PlaceErrorAsync(req, vehicle.Id, places, ct) is { } placeError) return ApiProblems.BadRequest(placeError);

            if (await schedules.CountAsync(vehicle.Id, ct) >= ClimateScheduleLimits.MaxPerVehicle)
                return ApiProblems.BadRequest("climateSchedule.limitReached",
                    $"A vehicle can have at most {ClimateScheduleLimits.MaxPerVehicle} climate schedules");

            var now = clock.GetUtcNow().UtcDateTime;
            var usual = await UsualAsync(req, vehicle.Id, valid!, departures, now, ct);
            var schedule = new ClimateSchedule { VehicleId = vehicle.Id };
            Apply(schedule, req, valid!, now, usual);
            await schedules.AddAsync(schedule, ct);

            return Results.Ok(ToDto(schedule));
        })
        .Produces<ClimateScheduleDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Create a climate schedule");

        group.MapPut("/{id:int}", async (
            HttpContext httpContext, int id, ClimateScheduleRequest req, IClimateScheduleRepository schedules,
            ICommutePlaceRepository places, DepartureLookup departures, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            var (valid, error) = Validate(req);
            if (error is not null) return ApiProblems.BadRequest(error);
            if (await PlaceErrorAsync(req, vehicle.Id, places, ct) is { } placeError) return ApiProblems.BadRequest(placeError);

            var now = clock.GetUtcNow().UtcDateTime;
            var usual = await UsualAsync(req, vehicle.Id, valid!, departures, now, ct);
            var schedule = await schedules.UpdateAsync(vehicle.Id, id, s => Apply(s, req, valid!, now, usual), ct);
            return schedule is null ? Results.NotFound() : Results.Ok(ToDto(schedule));
        })
        .Produces<ClimateScheduleDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Replace a climate schedule's settings, including whether it is switched on");

        group.MapDelete("/{id:int}", async (
            HttpContext httpContext, int id, IClimateScheduleRepository schedules, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            return await schedules.DeleteAsync(vehicle.Id, id, ct) ? Results.Ok() : Results.NotFound();
        })
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Delete a climate schedule");

        group.MapPost("/{id:int}/skip", async (
            HttpContext httpContext, int id, SkipClimateRunRequest req, IClimateScheduleRepository schedules,
            DepartureLookup departures, CancellationToken ct) =>
        {
            var skipped = false;
            var schedule = await ReplanAsync(httpContext.ResolvedVehicle().Id, id, schedules, departures, clock,
                (s, zone, now, usual) => skipped = ClimateScheduleSkip.TrySkip(s, req.RunUtc.UtcDateTime, zone, now, usual), ct);
            if (schedule is null) return Results.NotFound();
            return skipped
                ? Results.Ok(ToDto(schedule))
                : ApiProblems.Problem(StatusCodes.Status409Conflict, "climateSchedule.runGone",
                    "That is not the schedule's next run: it has started already, or the schedule was changed");
        })
        .Produces<ClimateScheduleDto>()
        .Produces(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .WithSummary("Skip a schedule's next run, named by its nextRunUtc. A repeating schedule goes on with the day after it, a one-off switches off; 409 when that run is not the next one any more");

        group.MapDelete("/{id:int}/skip", async (
            HttpContext httpContext, int id, IClimateScheduleRepository schedules, DepartureLookup departures, CancellationToken ct) =>
        {
            var schedule = await ReplanAsync(httpContext.ResolvedVehicle().Id, id, schedules, departures, clock,
                ClimateScheduleSkip.Undo, ct);
            return schedule is null ? Results.NotFound() : Results.Ok(ToDto(schedule));
        })
        .Produces<ClimateScheduleDto>()
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Run a skipped run after all. Changes nothing when none was skipped, or its time has passed");

        var defaults = app.ServiceProvider.GetRequiredService<VehicleDefaults>();
        group.MapPost("/defrost-before-departure", async (
            HttpContext httpContext, FrostDefrostBooker booker, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            var booking = await booker.BookAsync(vehicle, VehicleSettingsResolver.Resolve(vehicle, defaults).ClimateRunMinutes, ct);
            return booking.Outcome switch
            {
                DefrostBookingOutcome.NoDeparture => ApiProblems.Problem(StatusCodes.Status409Conflict, "climateSchedule.noDeparture",
                    "The car is not parked at a saved place it leaves at a usual time"),
                DefrostBookingOutcome.LimitReached => ApiProblems.BadRequest("climateSchedule.limitReached",
                    $"A vehicle can have at most {ClimateScheduleLimits.MaxPerVehicle} climate schedules"),
                _ => Results.Ok(ToDto(booking.Schedule!)),
            };
        })
        .Produces<ClimateScheduleDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .WithSummary("Book a one-off front defrost a quarter of an hour before the car usually leaves the saved place it is parked at, as the frost warning's button does. Answers the schedule that already runs before that departure, if there is one; 409 when the car is not parked at a place with a routine");

        return app;
    }

    /// <summary>A request's start time, days and time zone, read and checked.</summary>
    internal sealed record ValidSchedule(TimeOnly StartTime, ClimateScheduleDays Days, TimeZoneInfo Zone);

    internal static (ValidSchedule? Valid, ValidationError? Error) Validate(ClimateScheduleRequest req)
    {
        if (req.Name?.Trim().Length > ClimateScheduleLimits.NameMaxLength)
            return Refuse("nameTooLong", $"Name must be {ClimateScheduleLimits.NameMaxLength} characters or fewer");
        if (!TimeOfDayText.TryParse(req.StartTime, out var start))
            return Refuse("startTimeInvalid", "Start time must be a time of day as HH:mm");
        if (ClimateScheduleDaysExtensions.FromIsoDays(req.Days ?? []) is not { } days)
            return Refuse("daysInvalid", "Days must be ISO weekday numbers from 1 (Monday) to 7 (Sunday), each once");
        if (req.TimeZoneId is not { Length: > 0 and <= ClimateScheduleLimits.TimeZoneIdMaxLength }
            || !TimeZoneInfo.TryFindSystemTimeZoneById(req.TimeZoneId, out var zone))
            return Refuse("timeZoneUnknown", "Time zone must be a known IANA time zone, such as Europe/Amsterdam");
        if (req.TemperatureC is < ClimateScheduleLimits.TemperatureMinC or > ClimateScheduleLimits.TemperatureMaxC)
            return Refuse("temperatureOutOfRange",
                $"Temperature must be between {ClimateScheduleLimits.TemperatureMinC} and {ClimateScheduleLimits.TemperatureMaxC} °C");
        if (req.SeatLeftLevel is < 0 or > ClimateScheduleLimits.SeatLevelMax
            || req.SeatRightLevel is < 0 or > ClimateScheduleLimits.SeatLevelMax)
            return Refuse("seatLevelOutOfRange", $"Seat heating levels must be between 0 and {ClimateScheduleLimits.SeatLevelMax}");
        if (OutOfRange(req.OnlyBelowC) || OutOfRange(req.OnlyAboveC))
            return Refuse("thresholdOutOfRange",
                $"Outside temperatures must be between {ClimateScheduleLimits.ThresholdMinC} and {ClimateScheduleLimits.ThresholdMaxC} °C");
        // Every temperature is either below a threshold or above one that is no higher, so the
        // condition would never skip a run.
        if (req.OnlyBelowC >= req.OnlyAboveC)
            return Refuse("conditionAlwaysTrue", "The 'colder than' temperature must be below the 'warmer than' one");
        if (req.DurationMinutes is { } minutes && !ClimateRunLimits.IsValidMinutes(minutes))
            return Refuse("durationInvalid",
                $"Duration must be {ClimateRunLimits.MinMinutes} to {ClimateRunLimits.MaxMinutes} minutes, in steps of {ClimateRunLimits.StepMinutes}");
        // Before the usual departure needs both: how long before, and from where.
        if ((req.DepartureLeadMinutes is null) != (req.PlaceId is null))
            return Refuse("departureIncomplete", "A schedule before the usual departure needs both its place and its lead time");
        if (req.DepartureLeadMinutes is { } lead && !ClimateScheduleLimits.IsValidLead(lead))
            return Refuse("leadInvalid",
                $"The lead time must be {ClimateScheduleLimits.LeadMinMinutes} to {ClimateScheduleLimits.LeadMaxMinutes} minutes, in steps of {ClimateScheduleLimits.LeadStepMinutes}");

        return (new ValidSchedule(start, days, zone), null);

        static (ValidSchedule?, ValidationError?) Refuse(string code, string message) =>
            (null, new ValidationError($"climateSchedule.{code}", message));

        static bool OutOfRange(double? celsius) =>
            celsius is { } c && (!double.IsFinite(c) || c < ClimateScheduleLimits.ThresholdMinC || c > ClimateScheduleLimits.ThresholdMaxC);
    }

    // The place has to be one of this car's: another car's routine says nothing about this one.
    private static async Task<ValidationError?> PlaceErrorAsync(
        ClimateScheduleRequest req, int vehicleId, ICommutePlaceRepository places, CancellationToken ct) =>
        req.PlaceId is { } placeId && (await places.ListAsync(vehicleId, ct)).All(p => p.Id != placeId)
            ? new ValidationError("climateSchedule.placeUnknown", "The place must be one of this vehicle's saved places")
            : null;

    private static Task<UsualDepartures> UsualAsync(
        ClimateScheduleRequest req, int vehicleId, ValidSchedule valid, DepartureLookup departures, DateTime nowUtc, CancellationToken ct) =>
        req.DepartureLeadMinutes is null
            ? Task.FromResult(UsualDepartures.None)
            : departures.ForPlaceAsync(vehicleId, req.PlaceId, valid.Zone, nowUtc, ct);

    // Changes when a saved schedule runs next, with the routine of its place at hand. Null when there
    // is no such schedule.
    private static async Task<ClimateSchedule?> ReplanAsync(
        int vehicleId, int id, IClimateScheduleRepository schedules, DepartureLookup departures, TimeProvider clock,
        Action<ClimateSchedule, TimeZoneInfo, DateTime, UsualDepartures> change, CancellationToken ct)
    {
        if ((await schedules.ListAsync(vehicleId, ct)).FirstOrDefault(s => s.Id == id) is not { } saved) return null;

        var now = clock.GetUtcNow().UtcDateTime;
        var zone = ZoneTime.FindOrUtc(saved.TimeZoneId);
        var usual = saved.StartsBeforeDeparture
            ? await departures.ForPlaceAsync(vehicleId, saved.PlaceId, zone, now, ct)
            : UsualDepartures.None;
        return await schedules.UpdateAsync(vehicleId, id, s => change(s, zone, now, usual), ct);
    }

    // Every save works out the next run afresh: a changed time or day moves it, switching off clears
    // it. A skipped run stays skipped only while the schedule still starts at the same times: a new
    // temperature is no reason to run after all, another time or switching it on again is.
    private static void Apply(ClimateSchedule schedule, ClimateScheduleRequest req, ValidSchedule valid, DateTime nowUtc, UsualDepartures usual)
    {
        var sameTimes = schedule.Enabled && req.Enabled
            && schedule.StartTime == valid.StartTime && schedule.Days == valid.Days && schedule.TimeZoneId == req.TimeZoneId
            && schedule.DepartureLeadMinutes == req.DepartureLeadMinutes && schedule.PlaceId == req.PlaceId;
        if (!sameTimes) schedule.SkippedRunUtc = null;

        schedule.Name = string.IsNullOrWhiteSpace(req.Name) ? null : req.Name.Trim();
        schedule.Enabled = req.Enabled;
        schedule.StartTime = valid.StartTime;
        schedule.Days = valid.Days;
        schedule.TimeZoneId = req.TimeZoneId;
        schedule.Mode = req.Mode;
        schedule.TemperatureC = req.TemperatureC;
        schedule.RearDefroster = req.RearDefroster;
        schedule.SeatLeftLevel = req.SeatLeftLevel;
        schedule.SeatRightLevel = req.SeatRightLevel;
        schedule.OnlyBelowC = req.OnlyBelowC;
        schedule.OnlyAboveC = req.OnlyAboveC;
        // Left out by a caller from before durations, the car's own 10 minutes.
        schedule.DurationMinutes = req.DurationMinutes ?? ClimateRunLimits.MinMinutes;
        schedule.DepartureLeadMinutes = req.DepartureLeadMinutes;
        schedule.PlaceId = req.PlaceId;
        ClimateScheduleCalendar.PlanNextRun(schedule, valid.Zone, nowUtc, usual);
    }

    internal static ClimateScheduleDto ToDto(ClimateSchedule s) => new(
        s.Id, s.Name, s.Enabled,
        TimeOfDayText.ToText(s.StartTime), s.Days.ToIsoDays(), s.TimeZoneId,
        s.Mode, s.TemperatureC, s.RearDefroster, s.SeatLeftLevel, s.SeatRightLevel,
        s.OnlyBelowC, s.OnlyAboveC, s.DurationMinutes,
        AsUtc(s.NextRunUtc), AsUtc(s.LastRunAt), s.LastRunOutcome, s.LastRunFailedCommand, s.LastRunDetail,
        s.DepartureLeadMinutes, s.PlaceId, AsUtc(s.SkippedRunUtc));

    // Postgres hands timestamps back as UTC, the in-memory demo database without a kind; either
    // way they are UTC and must serialize with their Z.
    private static DateTime? AsUtc(DateTime? value) =>
        value is { } v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : null;
}

/// <summary>
/// A schedule's settings. StartTime is the time of day as HH:mm in TimeZoneId (an IANA time zone,
/// such as Europe/Amsterdam); Days are ISO weekday numbers (Monday 1 to Sunday 7), and none runs
/// the schedule once. DurationMinutes is how long climate stays on: 10 to 40 in steps of 10, 10
/// when left out. With DepartureLeadMinutes (5 to 60 in steps of 5) and PlaceId (one of the
/// vehicle's commute places), it starts that long before the car usually leaves that place on each
/// day instead of at StartTime, and only on days the car has a routine.
/// </summary>
public record ClimateScheduleRequest(
    string? Name, bool Enabled, string StartTime, int[]? Days, string TimeZoneId,
    ClimateScheduleMode Mode, int TemperatureC, bool RearDefroster, int SeatLeftLevel, int SeatRightLevel,
    double? OnlyBelowC, double? OnlyAboveC, int? DurationMinutes = null,
    int? DepartureLeadMinutes = null, int? PlaceId = null);

/// <summary>The run to skip, by when it starts: the schedule's nextRunUtc, to the minute.</summary>
public record SkipClimateRunRequest(DateTimeOffset RunUtc);

/// <summary>
/// A climate schedule. NextRunUtc is when it runs next, null while it is switched off. SkippedRunUtc
/// is the run last skipped, which can be undone while it is still ahead.
/// </summary>
public record ClimateScheduleDto(
    int Id, string? Name, bool Enabled, string StartTime, int[] Days, string TimeZoneId,
    ClimateScheduleMode Mode, int TemperatureC, bool RearDefroster, int SeatLeftLevel, int SeatRightLevel,
    double? OnlyBelowC, double? OnlyAboveC, int DurationMinutes,
    DateTime? NextRunUtc, DateTime? LastRunAt, ClimateScheduleOutcome? LastRunOutcome,
    string? LastRunFailedCommand, string? LastRunDetail,
    int? DepartureLeadMinutes = null, int? PlaceId = null, DateTime? SkippedRunUtc = null);
