using GarageStack.Api.Reference;
using GarageStack.Api.Services;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Scalar.AspNetCore;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// A vehicle's climate run: climate kept on longer than the car's own 10 minutes. The page starts
/// one once its climate command went through; the Worker starts climate again each time a cycle
/// runs out (ClimateRunService).
/// </summary>
public static class ClimateRunEndpoints
{
    public const string NoRunCode = "climateRun.none";
    public const string MinutesInvalidCode = "climateRun.minutesInvalid";

    public static IEndpointRouteBuilder MapClimateRunEndpoints(this IEndpointRouteBuilder app)
    {
        // The clock, not request input.
        var clock = app.ServiceProvider.GetRequiredService<TimeProvider>();
        var defaults = app.ServiceProvider.GetRequiredService<VehicleDefaults>();
        var group = app.MapGroup("/api/vehicles/{vin}/climate-run")
            .WithTags("Climate runs")
            .RequireAuthorization()
            .ResolvesVehicle();

        group.MapGet("/", async (HttpContext httpContext, IClimateRunRepository runs, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            return await runs.GetAsync(vehicle.Id, ct) is { } run ? Results.Ok(ToDto(run)) : Results.NoContent();
        })
        .Produces<ClimateRunDto>()
        .Produces(StatusCodes.Status204NoContent)
        .WithSummary("Get the vehicle's climate run: the one going on, or the last one and why it ended");

        group.MapPut("/", async (
            HttpContext httpContext, ClimateRunRequest req, IClimateRunRepository runs,
            ClimateRunBroadcaster broadcaster, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            var minutes = req.Minutes ?? VehicleSettingsResolver.Resolve(vehicle, defaults).ClimateRunMinutes;
            if (!ClimateRunLimits.IsValidMinutes(minutes))
                return ApiProblems.BadRequest(MinutesInvalidCode,
                    $"Minutes must be {ClimateRunLimits.MinMinutes} to {ClimateRunLimits.MaxMinutes}, in steps of {ClimateRunLimits.StepMinutes}");

            var now = clock.GetUtcNow().UtcDateTime;
            var run = await runs.StartAsync(new ClimateRun
            {
                VehicleId = vehicle.Id,
                Mode = req.Mode,
                StartedAt = now,
                CycleStartedAt = now,
                Until = now.AddMinutes(minutes),
            }, ct);
            await broadcaster.ChangedAsync(vehicle.Id, ct);
            return Results.Ok(ToDto(run));
        })
        .Produces<ClimateRunDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Start a climate run once climate is on, in place of the vehicle's last one; minutes left out take the vehicle's default");

        group.MapPost("/extend", async (
            HttpContext httpContext, IClimateRunRepository runs, ClimateRunBroadcaster broadcaster, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            var now = clock.GetUtcNow().UtcDateTime;
            var run = await runs.UpdateAsync(vehicle.Id, r => Extend(r, now), ct: ct);
            if (run is null || !run.IsActive)
                return ApiProblems.Problem(StatusCodes.Status409Conflict, NoRunCode,
                    "The vehicle has no climate run to extend: switch climate on first");

            await broadcaster.ChangedAsync(vehicle.Id, ct);
            return Results.Ok(ToDto(run));
        })
        .Produces<ClimateRunDto>()
        .ProducesProblem(StatusCodes.Status409Conflict)
        .WithBadge(ApiReferenceText.SendsToCarBadge)
        .WithSummary($"Keep climate on for another {ClimateRunLimits.StepMinutes} minutes, up to {ClimateRunLimits.MaxMinutes} from now; also takes up a run that finished in the last {ClimateRunLimits.StepMinutes}");

        group.MapDelete("/", async (
            HttpContext httpContext, IClimateRunRepository runs, ClimateRunBroadcaster broadcaster, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            if (await StopAsync(vehicle.Id, runs, clock, ct))
                await broadcaster.ChangedAsync(vehicle.Id, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .WithSummary("Stop keeping climate on: the current cycle still runs its course unless climate is switched off");

        return app;
    }

    /// <summary>
    /// Extends <paramref name="run"/> by one step. A run that finished less than one cycle ago is
    /// taken up again: its last cycle ran out, so the Worker starts climate again at once. False
    /// for a run that ended any other way, or longer ago.
    /// </summary>
    internal static bool Extend(ClimateRun run, DateTime nowUtc)
    {
        if (!run.IsActive)
        {
            if (run.EndReason != ClimateRunEnd.Finished || nowUtc - run.EndedAt > ClimateRunLimits.Cycle) return false;
            run.EndedAt = null;
            run.EndReason = null;
            run.EndDetail = null;
        }

        run.Until = ClimateRunPlanner.ExtendedUntil(run, nowUtc);
        // The new end is announced again.
        run.EndingNotifiedAt = null;
        return true;
    }

    /// <summary>Ends the vehicle's run as stopped by the user; false when none was going on.</summary>
    internal static async Task<bool> StopAsync(int vehicleId, IClimateRunRepository runs, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var stopped = false;
        await runs.UpdateAsync(vehicleId, r =>
        {
            if (!r.IsActive) return false;
            r.EndedAt = now;
            r.EndReason = ClimateRunEnd.Stopped;
            stopped = true;
            return true;
        }, ct: ct);
        return stopped;
    }

    internal static ClimateRunDto ToDto(ClimateRun r)
    {
        var restartAt = ClimateRunPlanner.RestartAt(r);
        return new ClimateRunDto(
            r.Mode, AsUtc(r.StartedAt), AsUtc(r.Until), r.IsActive, r.Restarts,
            r.IsActive && restartAt < r.Until ? AsUtc(restartAt) : null,
            r.EndedAt is { } ended ? AsUtc(ended) : null, r.EndReason, r.EndDetail);
    }

    // Postgres hands timestamps back as UTC, the in-memory demo database without a kind; either
    // way they are UTC and must serialize with their Z.
    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
}

/// <summary>A climate run to start.</summary>
/// <param name="Mode">The climate mode that is on, which each restart sends again: on, blowingonly or front.</param>
/// <param name="Minutes">How long to keep climate on: 10 to 40, in steps of 10. Left out, the vehicle's default (CLIMATE_RUN_MINUTES, or its own setting).</param>
public record ClimateRunRequest(ClimateScheduleMode Mode, int? Minutes);

/// <summary>A vehicle's climate run.</summary>
/// <param name="Mode">The climate mode each restart sends.</param>
/// <param name="StartedAt">When the run started.</param>
/// <param name="Until">When it ends, or ended at the latest.</param>
/// <param name="Active">Whether it goes on.</param>
/// <param name="Restarts">How many times climate was started again.</param>
/// <param name="NextRestartAt">When climate is started again next, or null when the run ends first or is over.</param>
/// <param name="EndedAt">When it ended, or null while it goes on.</param>
/// <param name="EndReason">Why it ended: finished, stopped, switchedOff, driven, restartFailed or restartUnanswered.</param>
/// <param name="EndDetail">The car's reason when it refused to start climate again.</param>
public record ClimateRunDto(
    ClimateScheduleMode Mode, DateTime StartedAt, DateTime Until, bool Active, int Restarts,
    DateTime? NextRestartAt, DateTime? EndedAt, ClimateRunEnd? EndReason, string? EndDetail);
