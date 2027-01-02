using GarageStack.Api.Hubs;
using GarageStack.Api.Reference;
using GarageStack.Api.Services;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Demo;
using Microsoft.AspNetCore.SignalR;
using Scalar.AspNetCore;

namespace GarageStack.Api.Endpoints;

public static class DemoEndpoints
{
    public static IEndpointRouteBuilder MapDemoEndpoints(
        this IEndpointRouteBuilder app,
        ITelemetryRepository telemetry)
    {
        var demoRepo = telemetry as DemoTelemetryRepository
            ?? throw new InvalidOperationException(
                $"{nameof(MapDemoEndpoints)} requires {nameof(DemoTelemetryRepository)} to be registered as {nameof(ITelemetryRepository)} - check demo mode DI wiring in Program.cs.");

        var group = app.MapGroup("/api/demo")
            .WithTags("Demo")
            .WithBadge(ApiReferenceText.DemoOnlyBadge)
            .RequireAuthorization();

        group.MapGroup("/status/{vin}")
            .ResolvesVehicle()
            .MapPost("/", async (
                HttpContext httpContext, DemoStatusOverrideDto dto, IHubContext<TelemetryHub> hub, TimeProvider clock,
                CancellationToken ct) =>
            {
                var vehicle = httpContext.ResolvedVehicle();
                var vehicleId = vehicle.Id;
                var wasRunning = (await demoRepo.GetMergedLatestAsync(vehicleId, ct))?.EngineRunning == true;
                demoRepo.ApplyOverride(vehicleId, dto);
                var snapshot = await demoRepo.GetMergedLatestAsync(vehicleId, ct);
                // Switched off (parked, or the engine alone): the car parked, as the Worker records it
                // for a real car, so what goes by the last parking (a live trip link ending with its
                // drive) follows the controls.
                if (wasRunning && snapshot?.EngineRunning != true)
                    vehicle.LastParkedAt = clock.GetUtcNow().UtcDateTime;
                // Out to the car's viewers as a real car's new reading goes, so every open dashboard
                // follows the change live, not only the page that made it.
                if (snapshot is not null)
                    await hub.Clients.Group(TelemetryHub.GroupFor(vehicleId)).SendAsync("telemetryUpdated", snapshot, ct);
                return Results.NoContent();
            })
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Override one demo car's status fields, as the Demo Controls panel does; the other car keeps its own")
            .WithDescription("The car's new state goes out live to its viewers, as a real car's reading does. drivenOnKm drives a car on the road on along the road ahead of its trip in progress, and 0 puts it back.");

        var gatewaySignIn = app.ServiceProvider.GetRequiredService<GatewaySignInMonitor>();
        // The demo has no Worker heartbeat to say so: its gateway is signed in until the controls
        // say otherwise, so the connection details do not call it unknown.
        gatewaySignIn.Assume(true);
        group.MapPost("/gateway", async (DemoGatewayDto dto, CancellationToken ct) =>
            {
                await gatewaySignIn.UpdateAsync(dto.SignedIn, ct);
                return Results.NoContent();
            })
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Make the demo gateway signed in to the MG account or not, as the Demo Controls panel does");

        var phoneFusion = app.ServiceProvider.GetRequiredService<PhoneFusionMonitor>();
        group.MapPost("/phone-gps", (DemoPhoneGpsDto dto, TimeProvider clock) =>
            {
                phoneFusion.Play(dto.Paused
                    ? new PhoneFusionPause(DawarichException.Unreachable, clock.GetUtcNow().UtcDateTime.AddDays(-2))
                    : null, waitingTrips: 4);
                return Results.NoContent();
            })
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Make phone GPS stand still because Dawarich cannot be reached, or work again, as the Demo Controls panel does");

        var releases = app.ServiceProvider.GetRequiredService<DemoReleaseSource>();
        group.MapPost("/releases", async (DemoReleasesDto dto, UpdateCheckService updates, CancellationToken ct) =>
            {
                releases.NewerOut = dto.NewerOut;
                await updates.CheckAsync(ct);
                return Results.NoContent();
            })
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Bring newer sample releases out or take them back, as the Demo Controls panel does");

        return app;
    }
}

/// <summary>What the demo gateway should say about its MG sign-in.</summary>
/// <param name="SignedIn">False plays a failed sign-in, true a good one.</param>
public sealed record DemoGatewayDto(bool SignedIn);

/// <summary>Whether the demo's phone GPS stands still, since two days ago.</summary>
public sealed record DemoPhoneGpsDto(bool Paused);

/// <summary>Whether releases newer than the demo's own are out.</summary>
public sealed record DemoReleasesDto(bool NewerOut);
